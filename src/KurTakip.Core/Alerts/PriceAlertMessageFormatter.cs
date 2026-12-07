using System.Globalization;
using System.Net;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;

namespace KurTakip.Core.Alerts;

/// <summary>Fiyat alarmını Telegram HTML biçimli, Türkçe bir mesaja dönüştürür.</summary>
public static class PriceAlertMessageFormatter
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private const string PriceFormat = "#,##0.00##";
    private const string DateFormat = "dd.MM.yyyy HH:mm:ss";

    public static string Format(PriceAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        var isUp = alert.Direction == AlertDirection.Up;
        var icon = isUp ? "🔺" : "🔻";
        var verb = isUp ? "yükseldi" : "düştü";
        var priceLabel = alert.PriceType switch
        {
            AlertPriceType.Buy => "alış",
            AlertPriceType.Mid => "ortalama",
            _ => "satış",
        };

        var name = WebUtility.HtmlEncode($"{alert.CurrencyName} ({alert.CurrencyCode})");

        return string.Join('\n',
            $"{icon} <b>{name} %{Percent(Math.Abs(alert.ChangePercent))} {verb}</b>",
            string.Empty,
            $"Dünkü kapanış ({alert.ReferenceDate.ToString(DateFormat, Turkish)}): <b>{Price(alert.ReferencePrice)} TL</b> ({priceLabel})",
            $"Güncel ({alert.PriceDate.ToString(DateFormat, Turkish)}): <b>{Price(alert.Price)} TL</b> ({priceLabel})",
            $"Fark: {Signed(alert.Price - alert.ReferencePrice)} TL ({(isUp ? "+" : "-")}%{Percent(Math.Abs(alert.ChangePercent))})",
            string.Empty,
            $"Alış: {Price(alert.CurrentBuy)} TL · Satış: {Price(alert.CurrentSell)} TL",
            $"Eşik: ±%{Percent(alert.ThresholdPercent)} · Banka: {WebUtility.HtmlEncode(alert.BankCode)}");
    }

    private static string Price(decimal value) => value.ToString(PriceFormat, Turkish);

    private static string Signed(decimal value) => (value >= 0 ? "+" : "-") + Math.Abs(value).ToString(PriceFormat, Turkish);

    private static string Percent(decimal value) => value.ToString("0.00", Turkish);
}
