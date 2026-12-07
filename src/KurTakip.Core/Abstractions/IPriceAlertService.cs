using KurTakip.Core.Models;

namespace KurTakip.Core.Abstractions;

/// <summary>Kaydedilen yeni bir snapshot için fiyat alarm kurallarını değerlendirir.</summary>
public interface IPriceAlertService
{
    /// <summary>İptal dışında istisna fırlatmaz; hatalar loglanır.</summary>
    Task EvaluateAsync(ExchangeRateResponse snapshot, CancellationToken cancellationToken);
}
