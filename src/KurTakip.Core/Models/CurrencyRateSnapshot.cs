namespace KurTakip.Core.Models;

/// <summary>Okuma tarafı için bir kur kaydının düz görünümü (API ve raporlama).</summary>
public sealed record CurrencyRateSnapshot(
    string CurrencyCode,
    string CurrencyName,
    string BankCode,
    decimal BankBuy,
    decimal BankSell,
    decimal ChangeRate,
    DateTimeOffset BankUpdateDate,
    DateTimeOffset CreatedAt);
