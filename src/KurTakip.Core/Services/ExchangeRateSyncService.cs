using KurTakip.Core.Abstractions;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Core.Validation;
using Microsoft.Extensions.Logging;

namespace KurTakip.Core.Services;

/// <summary>
/// Kur senkronizasyonunun ana iş akışı:
/// veriyi çek → son güncelleme tarihini karşılaştır → değişiklik yoksa çık → doğrula → tek transaction ile kaydet.
/// </summary>
/// <remarks>
/// Hata yönetimi bu sınıfta merkezileşir: her başarısız deneme loglanır ve senkronizasyon geçmişine
/// "Failed" olarak yazılır; son başarılı tarih değişmez, bu yüzden bir sonraki kontrolde aynı veri tekrar denenir.
/// Sadece iptal (uygulama kapanışı) dışarı fırlatılır.
/// </remarks>
public sealed partial class ExchangeRateSyncService : IExchangeRateSyncService
{
    private readonly IEnumerable<IExchangeRateProvider> _providers;
    private readonly IExchangeRateRepository _repository;
    private readonly IPriceAlertService _priceAlerts;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExchangeRateSyncService> _logger;

    public ExchangeRateSyncService(
        IEnumerable<IExchangeRateProvider> providers,
        IExchangeRateRepository repository,
        IPriceAlertService priceAlerts,
        TimeProvider timeProvider,
        ILogger<ExchangeRateSyncService> logger)
    {
        _providers = providers;
        _repository = repository;
        _priceAlerts = priceAlerts;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SyncResult>> SyncAllAsync(CancellationToken cancellationToken)
    {
        var results = new List<SyncResult>();

        // Bankalar sırayla işlenir: aynı DbContext paylaşılır ve her banka bağımsız sonuçlanır.
        foreach (var provider in _providers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await SyncBankAsync(provider, cancellationToken).ConfigureAwait(false));
        }

        return results;
    }

    /// <summary>Tek bir bankayı senkronize eder. İptal dışında istisna fırlatmaz.</summary>
    public async Task<SyncResult> SyncBankAsync(IExchangeRateProvider provider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);

        var bankCode = provider.BankCode;
        var startedAt = _timeProvider.GetUtcNow();
        ExchangeRateResponse? response = null;

        try
        {
            response = await provider.GetRatesAsync(cancellationToken).ConfigureAwait(false);
            LogParsed(_logger, bankCode, response.BankUpdateDate, response.Rates.Count);

            var lastSuccessfulUpdate = await _repository
                .GetLastSuccessfulUpdateAsync(bankCode, cancellationToken)
                .ConfigureAwait(false);
            LogLastSuccessfulUpdate(_logger, bankCode, lastSuccessfulUpdate);

            if (lastSuccessfulUpdate is { } last && response.BankUpdateDate <= last)
            {
                return NoChange(bankCode, response, last);
            }

            LogNewDataFound(_logger, bankCode, response.BankUpdateDate, lastSuccessfulUpdate);

            var errors = ExchangeRateResponseValidator.Validate(response);
            if (errors.Count > 0)
            {
                throw new ExchangeRateValidationException(errors);
            }

            var savedCount = await _repository.SaveRatesAsync(response, cancellationToken).ConfigureAwait(false);
            LogSaved(_logger, bankCode, response.BankUpdateDate, savedCount, response.Rates.Count);

            await EvaluatePriceAlertsAsync(response, cancellationToken).ConfigureAwait(false);

            return new SyncResult(bankCode, SyncOutcome.Success, response.BankUpdateDate, response.Rates.Count, savedCount);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogCancelled(_logger, bankCode);
            throw;
        }
        catch (ExchangeRatePersistenceException ex) when (ex.IsDuplicateSnapshot)
        {
            // Başka bir süreç (ör. ikinci bir worker örneği) aynı snapshot'ı az önce kaydetmiş.
            // Veri zaten tutarlı, başarısızlık olarak işaretlemeye gerek yok.
            LogDuplicateSnapshot(_logger, bankCode, response?.BankUpdateDate);
            return new SyncResult(bankCode, SyncOutcome.NoChange, response?.BankUpdateDate, response?.Rates.Count ?? 0);
        }
        catch (Exception ex)
        {
            LogFailure(ex, bankCode);
            var fetchedAt = response?.FetchedAt is { } f && f != default ? f : startedAt;
            await RecordFailureAsync(bankCode, fetchedAt, response?.BankUpdateDate, ex, cancellationToken).ConfigureAwait(false);
            return new SyncResult(bankCode, SyncOutcome.Failed, response?.BankUpdateDate, response?.Rates.Count ?? 0, ErrorMessage: ex.Message);
        }
    }

    /// <summary>
    /// Snapshot kaydedildikten sonra fiyat alarmlarını değerlendirir. Buradaki bir hata kaydedilmiş snapshot'ı
    /// ve senkronizasyon sonucunu etkilemez.
    /// </summary>
    private async Task EvaluatePriceAlertsAsync(ExchangeRateResponse response, CancellationToken cancellationToken)
    {
        try
        {
            await _priceAlerts.EvaluateAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogPriceAlertsFailed(_logger, ex, response.BankCode);
        }
    }

    private SyncResult NoChange(string bankCode, ExchangeRateResponse response, DateTimeOffset lastSuccessfulUpdate)
    {
        if (response.BankUpdateDate < lastSuccessfulUpdate)
        {
            // Banka (ör. önbellekten) daha eski bir tablo döndürdü; geriye dönük snapshot oluşturulmaz.
            LogStaleData(_logger, bankCode, response.BankUpdateDate, lastSuccessfulUpdate);
        }
        else
        {
            LogNoChange(_logger, bankCode, response.BankUpdateDate);
        }

        return new SyncResult(bankCode, SyncOutcome.NoChange, response.BankUpdateDate, response.Rates.Count);
    }

    private void LogFailure(Exception exception, string bankCode)
    {
        switch (exception)
        {
            case ExchangeRateFetchException:
                LogFetchFailed(_logger, bankCode, exception.Message);
                break;
            case ExchangeRateParseException:
                LogParseFailed(_logger, exception, bankCode);
                break;
            case ExchangeRateValidationException:
                LogValidationFailed(_logger, bankCode, exception.Message);
                break;
            case ExchangeRatePersistenceException:
                LogPersistenceFailed(_logger, exception, bankCode);
                break;
            default:
                LogUnexpectedError(_logger, exception, bankCode);
                break;
        }
    }

    private async Task RecordFailureAsync(
        string bankCode,
        DateTimeOffset fetchedAt,
        DateTimeOffset? bankUpdateDate,
        Exception exception,
        CancellationToken cancellationToken)
    {
        try
        {
            await _repository
                .RecordFailedSyncAsync(bankCode, fetchedAt, bankUpdateDate, $"{exception.GetType().Name}: {exception.Message}", cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Veritabanı erişilemiyorsa hata kaydı da yazılamaz; worker'ı durdurmamak için sadece loglanır.
            LogRecordFailureFailed(_logger, ex, bankCode);
        }
    }

    [LoggerMessage(EventId = 2000, Level = LogLevel.Information,
        Message = "{BankCode}: Bankanın son güncelleme tarihi {BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz}, ayrıştırılan para birimi sayısı: {ParsedCount}")]
    private static partial void LogParsed(ILogger logger, string bankCode, DateTimeOffset bankUpdateDate, int parsedCount);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information,
        Message = "{BankCode}: Veritabanındaki son başarılı güncelleme tarihi: {LastSuccessfulUpdate:dd.MM.yyyy HH:mm:ss zzz}")]
    private static partial void LogLastSuccessfulUpdate(ILogger logger, string bankCode, DateTimeOffset? lastSuccessfulUpdate);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information,
        Message = "{BankCode}: Yeni veri bulunmadı, güncelleme tarihi değişmemiş ({BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz}). Kayıt yapılmadı")]
    private static partial void LogNoChange(ILogger logger, string bankCode, DateTimeOffset bankUpdateDate);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Warning,
        Message = "{BankCode}: Banka son başarılı kayıttan ({LastSuccessfulUpdate:dd.MM.yyyy HH:mm:ss zzz}) daha eski bir tarih döndürdü ({BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz}). Kayıt yapılmadı")]
    private static partial void LogStaleData(ILogger logger, string bankCode, DateTimeOffset bankUpdateDate, DateTimeOffset lastSuccessfulUpdate);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Information,
        Message = "{BankCode}: Yeni kur verisi bulundu. Banka: {BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz}, önceki: {LastSuccessfulUpdate:dd.MM.yyyy HH:mm:ss zzz}")]
    private static partial void LogNewDataFound(ILogger logger, string bankCode, DateTimeOffset bankUpdateDate, DateTimeOffset? lastSuccessfulUpdate);

    [LoggerMessage(EventId = 2005, Level = LogLevel.Information,
        Message = "{BankCode}: Snapshot kaydedildi ({BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz}). Veritabanına yazılan kur: {SavedCount}, ayrıştırılan: {ParsedCount}")]
    private static partial void LogSaved(ILogger logger, string bankCode, DateTimeOffset bankUpdateDate, int savedCount, int parsedCount);

    [LoggerMessage(EventId = 2010, Level = LogLevel.Error,
        Message = "{BankCode}: Banka verisi alınamadı: {Reason}")]
    private static partial void LogFetchFailed(ILogger logger, string bankCode, string reason);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Error,
        Message = "{BankCode}: HTML ayrıştırma hatası")]
    private static partial void LogParseFailed(ILogger logger, Exception exception, string bankCode);

    [LoggerMessage(EventId = 2012, Level = LogLevel.Error,
        Message = "{BankCode}: Veri doğrulama hatası, hiçbir kayıt yapılmadı: {Reason}")]
    private static partial void LogValidationFailed(ILogger logger, string bankCode, string reason);

    [LoggerMessage(EventId = 2013, Level = LogLevel.Error,
        Message = "{BankCode}: Veritabanı hatası, kayıt yapılmadı")]
    private static partial void LogPersistenceFailed(ILogger logger, Exception exception, string bankCode);

    [LoggerMessage(EventId = 2014, Level = LogLevel.Error,
        Message = "{BankCode}: Senkronizasyonda beklenmeyen hata")]
    private static partial void LogUnexpectedError(ILogger logger, Exception exception, string bankCode);

    [LoggerMessage(EventId = 2015, Level = LogLevel.Error,
        Message = "{BankCode}: Başarısız senkronizasyon kaydı veritabanına yazılamadı")]
    private static partial void LogRecordFailureFailed(ILogger logger, Exception exception, string bankCode);

    [LoggerMessage(EventId = 2016, Level = LogLevel.Warning,
        Message = "{BankCode}: Snapshot ({BankUpdateDate:dd.MM.yyyy HH:mm:ss zzz}) zaten kayıtlı; başka bir süreç tarafından kaydedilmiş")]
    private static partial void LogDuplicateSnapshot(ILogger logger, string bankCode, DateTimeOffset? bankUpdateDate);

    [LoggerMessage(EventId = 2018, Level = LogLevel.Error,
        Message = "{BankCode}: Fiyat alarmları değerlendirilemedi (snapshot kaydı etkilenmedi)")]
    private static partial void LogPriceAlertsFailed(ILogger logger, Exception exception, string bankCode);

    [LoggerMessage(EventId = 2017, Level = LogLevel.Information,
        Message = "{BankCode}: Senkronizasyon iptal edildi")]
    private static partial void LogCancelled(ILogger logger, string bankCode);
}
