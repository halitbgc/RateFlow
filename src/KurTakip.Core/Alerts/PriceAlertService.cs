using KurTakip.Core.Abstractions;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KurTakip.Core.Alerts;

/// <summary>
/// Her yeni snapshot'ta fiyat alarm kurallarını değerlendirir:
/// güncel fiyat, önceki günün (bankanın yerel tarihine göre) son kaydına göre eşik yüzdesi kadar
/// yükseldi veya düştüyse bildirim gönderir. Her yön için günde en fazla bir bildirim gider.
/// </summary>
/// <remarks>
/// Önce bildirim gönderilir, başarılı olursa kaydedilir. Gönderim başarısız olursa kayıt yapılmaz ve
/// bir sonraki snapshot'ta tekrar denenir.
/// </remarks>
public sealed partial class PriceAlertService : IPriceAlertService
{
    private readonly IPriceAlertRepository _repository;
    private readonly INotificationSender _sender;
    private readonly PriceAlertSettings _settings;
    private readonly TimeZoneInfo _timeZone;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PriceAlertService> _logger;

    public PriceAlertService(
        IPriceAlertRepository repository,
        INotificationSender sender,
        IOptions<PriceAlertSettings> settings,
        TimeProvider timeProvider,
        ILogger<PriceAlertService> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _repository = repository;
        _sender = sender;
        _settings = settings.Value;
        _timeZone = TimeZoneInfo.FindSystemTimeZoneById(_settings.TimeZoneId);
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task EvaluateAsync(ExchangeRateResponse snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!_settings.Enabled || !_sender.IsEnabled)
        {
            return;
        }

        foreach (var rule in _settings.Rules.Where(r => string.Equals(r.BankCode, snapshot.BankCode, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                await EvaluateRuleAsync(rule, snapshot, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Bir kuralın hatası diğer kuralları ve senkronizasyonu etkilemez; sonraki snapshot'ta tekrar denenir.
                LogRuleFailed(_logger, ex, rule.BankCode, rule.CurrencyCode);
            }
        }
    }

    private async Task EvaluateRuleAsync(PriceAlertRule rule, ExchangeRateResponse snapshot, CancellationToken cancellationToken)
    {
        var current = snapshot.Rates.FirstOrDefault(r => string.Equals(r.CurrencyCode, rule.CurrencyCode, StringComparison.OrdinalIgnoreCase));
        if (current is null)
        {
            return;
        }

        var (alertDate, startOfDay) = GetLocalDay(snapshot.BankUpdateDate);

        var reference = await _repository
            .GetLastRateBeforeAsync(snapshot.BankCode, current.CurrencyCode, startOfDay, cancellationToken)
            .ConfigureAwait(false);
        if (reference is null)
        {
            LogNoReference(_logger, snapshot.BankCode, current.CurrencyCode, startOfDay);
            return;
        }

        var referencePrice = SelectPrice(rule.PriceType, reference.BankBuy, reference.BankSell);
        var price = SelectPrice(rule.PriceType, current.BankBuy, current.BankSell);
        if (referencePrice <= 0)
        {
            return;
        }

        var changePercent = (price - referencePrice) / referencePrice * 100m;
        AlertDirection? direction =
            changePercent >= rule.ThresholdPercent ? AlertDirection.Up
            : changePercent <= -rule.ThresholdPercent ? AlertDirection.Down
            : null;

        if (direction is not { } dir)
        {
            return;
        }

        if (await _repository.IsAlertSentAsync(snapshot.BankCode, current.CurrencyCode, dir, alertDate, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var alert = new PriceAlert(
            snapshot.BankCode,
            current.CurrencyCode,
            current.CurrencyName,
            dir,
            alertDate,
            rule.ThresholdPercent,
            rule.PriceType,
            referencePrice,
            reference.BankUpdateDate,
            price,
            snapshot.BankUpdateDate,
            Math.Round(changePercent, 4, MidpointRounding.AwayFromZero),
            current.BankBuy,
            current.BankSell);

        LogAlertTriggered(_logger, alert.BankCode, alert.CurrencyCode, alert.ChangePercent, alert.ReferencePrice, alert.Price);

        await _sender.SendAsync(PriceAlertMessageFormatter.Format(alert), cancellationToken).ConfigureAwait(false);
        LogAlertSent(_logger, alert.BankCode, alert.CurrencyCode, alert.Direction);

        await _repository.RecordAlertAsync(alert, _timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bankanın yerel saat dilimine göre günün tarihi ve gece yarısı (başlangıç) anı.</summary>
    private (DateOnly Date, DateTimeOffset StartOfDay) GetLocalDay(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, _timeZone);
        var date = DateOnly.FromDateTime(local.DateTime);
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        return (date, new DateTimeOffset(midnight, _timeZone.GetUtcOffset(midnight)));
    }

    private static decimal SelectPrice(AlertPriceType type, decimal buy, decimal sell) => type switch
    {
        AlertPriceType.Buy => buy,
        AlertPriceType.Mid => (buy + sell) / 2m,
        _ => sell,
    };

    [LoggerMessage(EventId = 4000, Level = LogLevel.Warning,
        Message = "{BankCode}: Fiyat alarmı tetiklendi. {CurrencyCode} değişim: %{ChangePercent:0.00}, dünkü kapanış: {ReferencePrice}, güncel: {Price}")]
    private static partial void LogAlertTriggered(ILogger logger, string bankCode, string currencyCode, decimal changePercent, decimal referencePrice, decimal price);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Information,
        Message = "{BankCode}: {CurrencyCode} fiyat alarmı bildirimi gönderildi ({Direction})")]
    private static partial void LogAlertSent(ILogger logger, string bankCode, string currencyCode, AlertDirection direction);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Debug,
        Message = "{BankCode}: {CurrencyCode} için {StartOfDay:dd.MM.yyyy HH:mm zzz} öncesine ait referans (dünkü kapanış) kaydı yok; alarm değerlendirilmedi")]
    private static partial void LogNoReference(ILogger logger, string bankCode, string currencyCode, DateTimeOffset startOfDay);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Error,
        Message = "{BankCode}: {CurrencyCode} fiyat alarmı değerlendirilemedi veya bildirim gönderilemedi; sonraki güncellemede tekrar denenecek")]
    private static partial void LogRuleFailed(ILogger logger, Exception exception, string bankCode, string currencyCode);
}
