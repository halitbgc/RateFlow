using KurTakip.Core.Abstractions;
using KurTakip.Core.Entities;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KurTakip.Infrastructure.Persistence;

/// <summary>EF Core / SQL Server tabanlı kur deposu.</summary>
/// <remarks>
/// Yazma işlemleri tek bir transaction içinde ve EF'in execution strategy'si (geçici hatalarda yeniden deneme)
/// altında çalışır. Okuma sorguları AsNoTracking kullanır.
/// </remarks>
public sealed partial class ExchangeRateRepository : IExchangeRateRepository
{
    /// <summary>SQL Server benzersiz indeks/kısıt ihlali hata numaraları.</summary>
    private static readonly int[] UniqueViolationErrorNumbers = [2601, 2627];

    private const string SnapshotUniqueIndexName = "UX_CurrencyRate_Currency_Bank_UpdateDate";

    private readonly ExchangeRateDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExchangeRateRepository> _logger;

    public ExchangeRateRepository(ExchangeRateDbContext db, TimeProvider timeProvider, ILogger<ExchangeRateRepository> logger)
    {
        _db = db;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<DateTimeOffset?> GetLastSuccessfulUpdateAsync(string bankCode, CancellationToken cancellationToken)
    {
        // IX_BankSyncHistory_Bank_Status_LastUpdate indeksini kullanır. Başarısız denemeler dikkate alınmaz.
        return await _db.BankSyncHistories
            .AsNoTracking()
            .Where(h => h.BankCode == bankCode && h.Status == SyncStatus.Success)
            .MaxAsync(h => h.LastUpdateDate, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> SaveRatesAsync(ExchangeRateResponse response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);

        try
        {
            var strategy = _db.Database.CreateExecutionStrategy();
            return await strategy
                .ExecuteAsync(response, SaveSnapshotInTransactionAsync, verifySucceeded: null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not ExchangeRatePersistenceException)
        {
            var isDuplicate = IsDuplicateSnapshotViolation(ex);
            throw new ExchangeRatePersistenceException(
                isDuplicate
                    ? $"{response.BankCode}: {response.BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz} snapshot'ı zaten kayıtlı."
                    : $"{response.BankCode}: Kur verisi kaydedilemedi: {GetInnermostMessage(ex)}",
                ex)
            {
                IsDuplicateSnapshot = isDuplicate,
            };
        }
        finally
        {
            // Başarısız denemeden kalan izlenen entity'ler sonraki SaveChanges çağrılarına sızmasın.
            _db.ChangeTracker.Clear();
        }
    }

    private async Task<int> SaveSnapshotInTransactionAsync(
        DbContext context,
        ExchangeRateResponse response,
        CancellationToken cancellationToken)
    {
        // Execution strategy yeniden denediğinde temiz bir durumla başlanır.
        _db.ChangeTracker.Clear();

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _timeProvider.GetUtcNow();
            var currencies = await UpsertCurrenciesAsync(response.Rates, now, cancellationToken).ConfigureAwait(false);

            var rates = response.Rates
                .Select(item => (Item: item, Currency: currencies[item.CurrencyCode]))
                .Where(x => x.Currency.IsActive)
                .Select(x => new CurrencyRate
                {
                    Currency = x.Currency,
                    BankCode = response.BankCode,
                    BankBuy = x.Item.BankBuy,
                    BankSell = x.Item.BankSell,
                    ChangeRate = x.Item.ChangeRate,
                    BankUpdateDate = response.BankUpdateDate,
                    CreatedAt = now,
                })
                .ToList();

            _db.CurrencyRates.AddRange(rates);
            _db.BankSyncHistories.Add(new BankSyncHistory
            {
                BankCode = response.BankCode,
                LastUpdateDate = response.BankUpdateDate,
                FetchedAt = response.FetchedAt == default ? now : response.FetchedAt,
                Status = SyncStatus.Success,
                CurrencyCount = rates.Count,
            });

            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            LogTransactionCommitted(_logger, response.BankCode, response.BankUpdateDate, rates.Count);
            return rates.Count;
        }
        catch (Exception ex)
        {
            await RollbackAsync(transaction, response.BankCode, ex).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Snapshot'taki para birimlerini tek sorguda getirir; bilinmeyenleri pasif olarak ekler,
    /// adı değişenleri günceller. Kod → entity sözlüğü döner.
    /// </summary>
    private async Task<Dictionary<string, Currency>> UpsertCurrenciesAsync(
        IReadOnlyList<ExchangeRateItem> items,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var codes = items.Select(i => i.CurrencyCode).ToList();

        // Güncellenebilmeleri için izlenen (tracking) sorgu.
        var currencies = await _db.Currencies
            .Where(c => codes.Contains(c.Code))
            .ToDictionaryAsync(c => c.Code, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        foreach (var item in items)
        {
            if (!currencies.TryGetValue(item.CurrencyCode, out var currency))
            {
                currency = new Currency
                {
                    Code = item.CurrencyCode,
                    Name = item.CurrencyName,
                    CreatedAt = now.UtcDateTime,
                    IsActive = false,
                };
                _db.Currencies.Add(currency);
                currencies[item.CurrencyCode] = currency;
                LogCurrencyAdded(_logger, item.CurrencyCode, item.CurrencyName);
            }
            else if (!string.Equals(currency.Name, item.CurrencyName, StringComparison.Ordinal))
            {
                LogCurrencyRenamed(_logger, currency.Code, currency.Name, item.CurrencyName);
                currency.Name = item.CurrencyName;
            }
        }

        return currencies;
    }

    private async Task RollbackAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction, string bankCode, Exception cause)
    {
        try
        {
            // Kapanış iptali sırasında da geri alma tamamlansın diye token verilmez.
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            LogTransactionRolledBack(_logger, bankCode, GetInnermostMessage(cause));
        }
        catch (Exception rollbackEx)
        {
            // Bağlantı koptuysa SQL Server transaction'ı zaten geri alır.
            LogRollbackFailed(_logger, rollbackEx, bankCode);
        }
    }

    public async Task RecordFailedSyncAsync(
        string bankCode,
        DateTimeOffset fetchedAt,
        DateTimeOffset? bankUpdateDate,
        string errorMessage,
        CancellationToken cancellationToken)
    {
        _db.ChangeTracker.Clear();
        _db.BankSyncHistories.Add(new BankSyncHistory
        {
            BankCode = bankCode,
            LastUpdateDate = bankUpdateDate,
            FetchedAt = fetchedAt,
            Status = SyncStatus.Failed,
            CurrencyCount = 0,
            ErrorMessage = Truncate(errorMessage, BankSyncHistory.ErrorMessageMaxLength),
        });

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }
    }

    public async Task<IReadOnlyList<CurrencyRateSnapshot>> GetLatestRatesAsync(string bankCode, CancellationToken cancellationToken)
    {
        // Tek sorgu: en son snapshot tarihi alt sorgu (MAX) olarak hesaplanır.
        return await _db.CurrencyRates
            .AsNoTracking()
            .Where(r => r.BankCode == bankCode
                && r.BankUpdateDate == _db.CurrencyRates
                    .Where(x => x.BankCode == bankCode)
                    .Max(x => (DateTimeOffset?)x.BankUpdateDate))
            .OrderBy(r => r.Currency.Code)
            .Select(ToSnapshot)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CurrencyRateSnapshot>> GetRateHistoryAsync(
        string bankCode,
        string currencyCode,
        DateTimeOffset? fromDate,
        DateTimeOffset? toDate,
        CancellationToken cancellationToken)
    {
        var query = _db.CurrencyRates
            .AsNoTracking()
            .Where(r => r.BankCode == bankCode && r.Currency.Code == currencyCode);

        if (fromDate is { } from)
        {
            query = query.Where(r => r.BankUpdateDate >= from);
        }

        if (toDate is { } to)
        {
            query = query.Where(r => r.BankUpdateDate <= to);
        }

        return await query
            .OrderByDescending(r => r.BankUpdateDate)
            .Select(ToSnapshot)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static readonly System.Linq.Expressions.Expression<Func<CurrencyRate, CurrencyRateSnapshot>> ToSnapshot =
        r => new CurrencyRateSnapshot(
            r.Currency.Code,
            r.Currency.Name,
            r.BankCode,
            r.BankBuy,
            r.BankSell,
            r.ChangeRate,
            r.BankUpdateDate,
            r.CreatedAt);

    private static bool IsDuplicateSnapshotViolation(Exception exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqlException sql
                && UniqueViolationErrorNumbers.Contains(sql.Number)
                && sql.Message.Contains(SnapshotUniqueIndexName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string GetInnermostMessage(Exception exception)
    {
        var ex = exception;
        while (ex.InnerException is not null)
        {
            ex = ex.InnerException;
        }

        return ex.Message;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    [LoggerMessage(EventId = 3000, Level = LogLevel.Information,
        Message = "{BankCode}: Transaction başarılı. {BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz} snapshot'ı için {SavedCount} kur kaydı yazıldı")]
    private static partial void LogTransactionCommitted(ILogger logger, string bankCode, DateTimeOffset bankUpdateDate, int savedCount);

    [LoggerMessage(EventId = 3001, Level = LogLevel.Warning,
        Message = "{BankCode}: Transaction geri alındı (rollback). Sebep: {Reason}")]
    private static partial void LogTransactionRolledBack(ILogger logger, string bankCode, string reason);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Error,
        Message = "{BankCode}: Transaction geri alınırken hata oluştu")]
    private static partial void LogRollbackFailed(ILogger logger, Exception exception, string bankCode);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Information,
        Message = "Yeni para birimi eklendi (pasif): {CurrencyCode} - {CurrencyName}")]
    private static partial void LogCurrencyAdded(ILogger logger, string currencyCode, string currencyName);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Information,
        Message = "Para birimi adı güncellendi: {CurrencyCode} '{OldName}' → '{NewName}'")]
    private static partial void LogCurrencyRenamed(ILogger logger, string currencyCode, string oldName, string newName);
}
