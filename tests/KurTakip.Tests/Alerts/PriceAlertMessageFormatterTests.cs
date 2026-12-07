using KurTakip.Core.Alerts;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;

namespace KurTakip.Tests.Alerts;

public class PriceAlertMessageFormatterTests
{
    private static readonly TimeSpan Tr = TimeSpan.FromHours(3);

    private static PriceAlert Alert(AlertDirection direction, decimal price, decimal change, string name = "Altın") => new(
        "DUNYA_KATILIM", "XAU", name, direction, new DateOnly(2026, 12, 7), 2m, AlertPriceType.Sell,
        ReferencePrice: 6181.7092m, ReferenceDate: new DateTimeOffset(2026, 12, 6, 23, 59, 50, Tr),
        Price: price, PriceDate: new DateTimeOffset(2026, 12, 7, 11, 25, 33, Tr),
        ChangePercent: change, CurrentBuy: price - 40.6m, CurrentSell: price);

    [Fact]
    public void Format_Up_ContainsTurkishFormattedPricesAndDates()
    {
        var message = PriceAlertMessageFormatter.Format(Alert(AlertDirection.Up, 6315.5m, 2.1642m));

        Assert.Contains("🔺 <b>Altın (XAU) %2,16 yükseldi</b>", message, StringComparison.Ordinal);
        Assert.Contains("Dünkü kapanış (06.12.2026 23:59:50): <b>6.181,7092 TL</b> (satış)", message, StringComparison.Ordinal);
        Assert.Contains("Güncel (07.12.2026 11:25:33): <b>6.315,50 TL</b> (satış)", message, StringComparison.Ordinal);
        Assert.Contains("Fark: +133,7908 TL (+%2,16)", message, StringComparison.Ordinal);
        Assert.Contains("Alış: 6.274,90 TL · Satış: 6.315,50 TL", message, StringComparison.Ordinal);
        Assert.Contains("Eşik: ±%2,00", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_Down_UsesDownWording()
    {
        var message = PriceAlertMessageFormatter.Format(Alert(AlertDirection.Down, 6000m, -2.9395m));

        Assert.Contains("🔻 <b>Altın (XAU) %2,94 düştü</b>", message, StringComparison.Ordinal);
        Assert.Contains("Fark: -181,7092 TL (-%2,94)", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_EscapesHtmlInNames()
    {
        var message = PriceAlertMessageFormatter.Format(Alert(AlertDirection.Up, 6315.5m, 2.16m, name: "<script>&"));

        Assert.Contains("&lt;script&gt;&amp; (XAU)", message, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", message, StringComparison.Ordinal);
    }
}
