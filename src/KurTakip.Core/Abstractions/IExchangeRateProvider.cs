using KurTakip.Core.Models;

namespace KurTakip.Core.Abstractions;

/// <summary>
/// Bir bankanın kur verisini sağlar. Her banka kendi implementasyonuna sahiptir
/// ve hepsi ortak <see cref="ExchangeRateResponse"/> modelini döndürür.
/// </summary>
public interface IExchangeRateProvider
{
    /// <summary>Bankayı diğerlerinden ayıran kod (örn. DUNYA_KATILIM).</summary>
    string BankCode { get; }

    /// <summary>Bankanın güncel kurlarını çeker ve ayrıştırır.</summary>
    /// <exception cref="Exceptions.ExchangeRateFetchException">Veri bankadan alınamadığında.</exception>
    /// <exception cref="Exceptions.ExchangeRateParseException">Yanıt ayrıştırılamadığında.</exception>
    Task<ExchangeRateResponse> GetRatesAsync(CancellationToken cancellationToken);
}
