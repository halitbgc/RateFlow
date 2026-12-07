using KurTakip.Core.Entities;
using KurTakip.Core.Models;

namespace KurTakip.Core.Abstractions;

/// <summary>Fiyat alarmları için veri erişimi.</summary>
public interface IPriceAlertRepository
{
    /// <summary>Verilen andan önceki son kur kaydı (ör. dünün kapanışı); yoksa null.</summary>
    Task<CurrencyRateSnapshot?> GetLastRateBeforeAsync(
        string bankCode,
        string currencyCode,
        DateTimeOffset before,
        CancellationToken cancellationToken);

    /// <summary>Bu gün ve yön için alarm daha önce gönderilmiş mi.</summary>
    Task<bool> IsAlertSentAsync(
        string bankCode,
        string currencyCode,
        AlertDirection direction,
        DateOnly alertDate,
        CancellationToken cancellationToken);

    /// <summary>Gönderilen alarmı kaydeder. Aynı gün/yön zaten kayıtlıysa false döner.</summary>
    Task<bool> RecordAlertAsync(PriceAlert alert, DateTimeOffset sentAt, CancellationToken cancellationToken);
}
