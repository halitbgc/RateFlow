using KurTakip.Core.Abstractions;
using KurTakip.Core.Models;
using KurTakip.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace KurTakip.Worker;

/// <summary>
/// Kur senkronizasyonunu periyodik olarak tetikler. HTTP, HTML ve veritabanı işi yapmaz;
/// yalnızca <see cref="IExchangeRateSyncService"/>'i çağırır.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>İlk kontrol uygulama başlar başlamaz yapılır, sonra her <see cref="ExchangeRateSettings.PollingIntervalSeconds"/> saniyede bir.</item>
/// <item>Turlar tek bir döngüde sırayla çalışır: bir tur bitmeden sonraki başlamaz (çakışma olmaz).
/// Bir tur aralıktan uzun sürerse sonraki tur beklemeden başlar, araya giren turlar atlanır.</item>
/// <item>Her tur yeni bir DI scope'u (yeni DbContext) kullanır.</item>
/// <item>Hatalar loglanır, worker durmaz; uygulama kapanırken devam eden tur iptal edilir.</item>
/// <item>Ayarlar (Enabled, aralık) yeniden başlatmadan değiştirilebilir.</item>
/// </list>
/// </remarks>
public sealed partial class ExchangeRateWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<ExchangeRateSettings> _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExchangeRateWorker> _logger;

    public ExchangeRateWorker(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<ExchangeRateSettings> settings,
        TimeProvider timeProvider,
        ILogger<ExchangeRateWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogWorkerStarted(_logger, _settings.CurrentValue.PollingIntervalSeconds, _settings.CurrentValue.Enabled);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var startedAt = _timeProvider.GetTimestamp();
                var settings = _settings.CurrentValue;

                if (settings.Enabled)
                {
                    await RunOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                else
                {
                    LogDisabled(_logger);
                }

                var remaining = settings.PollingInterval - _timeProvider.GetElapsedTime(startedAt);
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, _timeProvider, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal kapanış.
        }

        LogWorkerStopped(_logger);
    }

    /// <summary>Tek bir senkronizasyon turu. İptal dışındaki hiçbir hata dışarı çıkmaz.</summary>
    internal async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        var startedAt = _timeProvider.GetTimestamp();
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var syncService = scope.ServiceProvider.GetRequiredService<IExchangeRateSyncService>();

            var results = await syncService.SyncAllAsync(stoppingToken).ConfigureAwait(false);

            if (_logger.IsEnabled(LogLevel.Debug))
            {
                var success = results.Count(r => r.Outcome == SyncOutcome.Success);
                var noChange = results.Count(r => r.Outcome == SyncOutcome.NoChange);
                var failed = results.Count(r => r.Outcome == SyncOutcome.Failed);
                var elapsedMs = (long)_timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
                LogRunCompleted(_logger, results.Count, success, noChange, failed, elapsedMs);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Örn. DI/konfigürasyon hatası. Worker çalışmaya devam eder, sonraki turda tekrar denenir.
            LogRunFailed(_logger, ex);
        }
    }

    [LoggerMessage(EventId = 100, Level = LogLevel.Information,
        Message = "ExchangeRateWorker çalışmaya başladı. Kontrol aralığı: {PollingIntervalSeconds} sn, Aktif: {Enabled}")]
    private static partial void LogWorkerStarted(ILogger logger, int pollingIntervalSeconds, bool enabled);

    [LoggerMessage(EventId = 101, Level = LogLevel.Information, Message = "ExchangeRateWorker durduruldu")]
    private static partial void LogWorkerStopped(ILogger logger);

    [LoggerMessage(EventId = 102, Level = LogLevel.Debug,
        Message = "Senkronizasyon turu tamamlandı. Banka: {BankCount}, Yeni: {SuccessCount}, Değişiklik yok: {NoChangeCount}, Hatalı: {FailedCount}, Süre: {ElapsedMs} ms")]
    private static partial void LogRunCompleted(ILogger logger, int bankCount, int successCount, int noChangeCount, int failedCount, long elapsedMs);

    [LoggerMessage(EventId = 103, Level = LogLevel.Error,
        Message = "Senkronizasyon turunda beklenmeyen hata; sonraki periyotta tekrar denenecek")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 104, Level = LogLevel.Debug,
        Message = "Senkronizasyon ayarlardan kapalı (ExchangeRateSettings:Enabled = false), tur atlandı")]
    private static partial void LogDisabled(ILogger logger);
}
