using KurTakip.Core.Abstractions;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KurTakip.Infrastructure.Persistence;

/// <summary>Fiyat alarmları için EF Core veri erişimi.</summary>
public sealed class PriceAlertRepository(ExchangeRateDbContext db) : IPriceAlertRepository
{
    private static readonly int[] UniqueViolationErrorNumbers = [2601, 2627];

    public async Task<CurrencyRateSnapshot?> GetLastRateBeforeAsync(
        string bankCode,
        string currencyCode,
        DateTimeOffset before,
        CancellationToken cancellationToken)
    {
        // UX_CurrencyRate_Currency_Bank_UpdateDate indeksi üzerinde tek satırlık geriye doğru arama.
        return await db.CurrencyRates
            .AsNoTracking()
            .Where(r => r.BankCode == bankCode && r.Currency.Code == currencyCode && r.BankUpdateDate < before)
            .OrderByDescending(r => r.BankUpdateDate)
            .Select(r => new CurrencyRateSnapshot(
                r.Currency.Code,
                r.Currency.Name,
                r.BankCode,
                r.BankBuy,
                r.BankSell,
                r.ChangeRate,
                r.BankUpdateDate,
                r.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<bool> IsAlertSentAsync(
        string bankCode,
        string currencyCode,
        AlertDirection direction,
        DateOnly alertDate,
        CancellationToken cancellationToken) =>
        db.PriceAlertNotifications
            .AsNoTracking()
            .AnyAsync(
                a => a.BankCode == bankCode
                    && a.Currency.Code == currencyCode
                    && a.Direction == direction
                    && a.AlertDate == alertDate,
                cancellationToken);

    public async Task<bool> RecordAlertAsync(PriceAlert alert, DateTimeOffset sentAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alert);

        var currencyId = await db.Currencies
            .Where(c => c.Code == alert.CurrencyCode)
            .Select(c => c.Id)
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);

        db.ChangeTracker.Clear();
        db.PriceAlertNotifications.Add(new PriceAlertNotification
        {
            BankCode = alert.BankCode,
            CurrencyId = currencyId,
            Direction = alert.Direction,
            AlertDate = alert.AlertDate,
            ThresholdPercent = alert.ThresholdPercent,
            ReferencePrice = alert.ReferencePrice,
            ReferenceDate = alert.ReferenceDate,
            Price = alert.Price,
            PriceDate = alert.PriceDate,
            ChangePercent = alert.ChangePercent,
            SentAt = sentAt,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrorNumbers.Contains(sql.Number))
        {
            // Aynı gün/yön için başka bir süreç kaydetmiş.
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
