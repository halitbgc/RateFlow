namespace KurTakip.Core.Models;

/// <summary>Bir bankanın tek bir para birimi için yayınladığı kur satırı.</summary>
/// <param name="CurrencyCode">Para birimi kodu (örn. USD, XAU).</param>
/// <param name="CurrencyName">Bankanın gösterdiği ad (örn. Amerikan doları).</param>
/// <param name="BankBuy">Banka alış fiyatı.</param>
/// <param name="BankSell">Banka satış fiyatı.</param>
/// <param name="ChangeRate">Değişim yüzdesi; negatif olabilir.</param>
public sealed record ExchangeRateItem(
    string CurrencyCode,
    string CurrencyName,
    decimal BankBuy,
    decimal BankSell,
    decimal ChangeRate);
