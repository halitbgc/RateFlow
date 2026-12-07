using KurTakip.Core.Entities;

namespace KurTakip.Core.Models;

/// <summary>Tetiklenmiş bir fiyat alarmı.</summary>
public sealed record PriceAlert(
    string BankCode,
    string CurrencyCode,
    string CurrencyName,
    AlertDirection Direction,
    DateOnly AlertDate,
    decimal ThresholdPercent,
    Alerts.AlertPriceType PriceType,
    decimal ReferencePrice,
    DateTimeOffset ReferenceDate,
    decimal Price,
    DateTimeOffset PriceDate,
    decimal ChangePercent,
    decimal CurrentBuy,
    decimal CurrentSell);
