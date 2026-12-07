using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using KurTakip.Tests.TestDoubles;
using Microsoft.Extensions.Options;

namespace KurTakip.Tests.Banks.DunyaKatilim;

public class DunyaKatilimHtmlParserTests
{
    /// <summary>Bankadan 07.12.2026'da alınmış gerçek yanıt.</summary>
    private const string LiveFixture = "currencies-2026-12-07.html";

    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    private readonly DunyaKatilimHtmlParser _parser = new(Options.Create(new DunyaKatilimOptions()));

    private ExchangeRateResponse ParseLive() => _parser.Parse(Fixture.DunyaKatilim(LiveFixture));

    private static ExchangeRateItem Rate(ExchangeRateResponse response, string code) =>
        Assert.Single(response.Rates, r => r.CurrencyCode == code);

    [Fact]
    public void Parse_LiveHtml_ReturnsAllCurrenciesInBankOrder()
    {
        var response = ParseLive();

        Assert.Equal(
            ["USD", "EUR", "GBP", "XAU", "XAG", "AUD", "CAD", "CNY", "JPY", "SAR", "CHF", "AED", "XPT", "XPD"],
            response.Rates.Select(r => r.CurrencyCode));
    }

    [Fact]
    public void Parse_LiveHtml_ReadsUsdBuyAndSell()
    {
        var usd = Rate(ParseLive(), "USD");

        Assert.Equal(50.9266m, usd.BankBuy);
        Assert.Equal(51.0204m, usd.BankSell);
        Assert.Equal(0.21m, usd.ChangeRate);
    }

    [Fact]
    public void Parse_LiveHtml_ReadsEurBuyAndSell()
    {
        var eur = Rate(ParseLive(), "EUR");

        Assert.Equal(55.1260m, eur.BankBuy);
        Assert.Equal(55.2990m, eur.BankSell);
        Assert.Equal(0.29m, eur.ChangeRate);
    }

    [Theory]
    [InlineData("XAU", "6141.3765", "6181.7092", "-0.20")]
    [InlineData("XPT", "2252.7100", "2350.8553", "1.59")]
    [InlineData("XPD", "1581.5400", "1656.0389", "1.63")]
    public void Parse_LiveHtml_HandlesThousandsSeparatorAndNegativeChange(string code, string buy, string sell, string change)
    {
        var rate = Rate(ParseLive(), code);

        Assert.Equal(decimal.Parse(buy, System.Globalization.CultureInfo.InvariantCulture), rate.BankBuy);
        Assert.Equal(decimal.Parse(sell, System.Globalization.CultureInfo.InvariantCulture), rate.BankSell);
        Assert.Equal(decimal.Parse(change, System.Globalization.CultureInfo.InvariantCulture), rate.ChangeRate);
    }

    [Theory]
    [InlineData("USD", "Amerikan doları")]
    [InlineData("GBP", "İngiliz sterlini")]
    [InlineData("XAU", "Altın")]
    [InlineData("XAG", "Gümüş")]
    [InlineData("CNY", "Çin yuanı")]
    [InlineData("CHF", "İsviçre frangı")]
    [InlineData("AED", "Birleşik Arap Emirlikleri dirhemi")]
    public void Parse_LiveHtml_DecodesTurkishCharactersInNames(string code, string expectedName)
    {
        Assert.Equal(expectedName, Rate(ParseLive(), code).CurrencyName);
    }

    [Fact]
    public void Parse_RawUtf8TurkishCharacters_AreReadAsIs()
    {
        // Entity yerine doğrudan UTF-8 karakter gelmesi durumu.
        var html = Fixture.DunyaKatilim("new-currency.html")
            .Replace("Alt&#x131;n (XAU)", "Gümüş külçe ÇĞİÖŞÜ çğıöşü (XAU)", StringComparison.Ordinal);

        Assert.Equal("Gümüş külçe ÇĞİÖŞÜ çğıöşü", Rate(_parser.Parse(html), "XAU").CurrencyName);
    }

    [Fact]
    public void Parse_LiveHtml_ReadsUpdateDateAsTurkeyTime()
    {
        var response = ParseLive();

        Assert.Equal(new DateTimeOffset(2026, 12, 7, 11, 3, 31, TurkeyOffset), response.BankUpdateDate);
        Assert.Equal(TurkeyOffset, response.BankUpdateDate.Offset);
        Assert.Equal(new DateTime(2026, 12, 7, 8, 3, 31, DateTimeKind.Utc), response.BankUpdateDate.UtcDateTime);
    }

    [Fact]
    public void Parse_LiveHtml_LeavesProviderFieldsEmpty()
    {
        var response = ParseLive();

        Assert.Equal(string.Empty, response.BankCode);
        Assert.Equal(default, response.FetchedAt);
    }

    [Theory]
    [InlineData("Son G&#xFC;ncelleme :7.12.2026 09:37:40", 7, 9)]
    [InlineData("Son G&#xFC;ncelleme : 07.12.2026 09:37:40", 7, 9)]
    [InlineData("Son Güncelleme :1.1.2027 0:05:00", 1, 0)]
    public void Parse_UpdateDateFormats_AreAccepted(string header, int expectedDay, int expectedHour)
    {
        var html = Fixture.DunyaKatilim("new-currency.html")
            .Replace("Son G&#xFC;ncelleme :7.12.2026 09:37:40", header, StringComparison.Ordinal);

        var date = _parser.Parse(html).BankUpdateDate;

        Assert.Equal(expectedDay, date.Day);
        Assert.Equal(expectedHour, date.Hour);
        Assert.Equal(TurkeyOffset, date.Offset);
    }

    [Fact]
    public void Parse_SameBankTimeParsedTwice_ProducesEqualDates()
    {
        var first = _parser.Parse(Fixture.DunyaKatilim("new-currency.html")).BankUpdateDate;
        var second = _parser.Parse(Fixture.DunyaKatilim("invalid-number.html").Replace("N/A", "1.00", StringComparison.Ordinal)).BankUpdateDate;

        Assert.Equal(first, second);
    }

    [Fact]
    public void Parse_UnknownCurrency_IsParsedDynamically()
    {
        var response = _parser.Parse(Fixture.DunyaKatilim("new-currency.html"));

        var qar = Rate(response, "QAR");
        Assert.Equal("Katar riyali", qar.CurrencyName);
        Assert.Equal(13.9001m, qar.BankBuy);
        Assert.Equal(14.2002m, qar.BankSell);
        Assert.Equal(-0.05m, qar.ChangeRate);
        Assert.Equal(6134.0089m, Rate(response, "XAU").BankBuy);
    }

    [Theory]
    [InlineData("missing-table.html", "Kur tablosu bulunamadı")]
    [InlineData("missing-update-date.html", "Son güncelleme bilgisi bulunamadı")]
    [InlineData("empty-table.html", "hiç satır bulunamadı")]
    [InlineData("missing-cell.html", "Eksik satır")]
    [InlineData("invalid-number.html", "EUR alış")]
    public void Parse_InvalidHtml_ThrowsParseExceptionWithoutPartialResult(string fixture, string expectedMessage)
    {
        var ex = Assert.Throws<ExchangeRateParseException>(() => _parser.Parse(Fixture.DunyaKatilim(fixture)));

        Assert.Contains(expectedMessage, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RowWithoutCurrencyCode_ThrowsParseException()
    {
        var html = Fixture.DunyaKatilim("new-currency.html")
            .Replace("Euro (EUR)", "Euro", StringComparison.Ordinal);

        var ex = Assert.Throws<ExchangeRateParseException>(() => _parser.Parse(html));

        Assert.Contains("Para birimi kodu okunamadı: 'Euro'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnreadableUpdateDate_ThrowsParseException()
    {
        var html = Fixture.DunyaKatilim("new-currency.html")
            .Replace("7.12.2026 09:37:40", "bilinmiyor", StringComparison.Ordinal);

        Assert.Throws<ExchangeRateParseException>(() => _parser.Parse(html));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<html><body>Not found</body></html>")]
    public void Parse_EmptyOrUnrelatedContent_ThrowsParseException(string html)
    {
        Assert.Throws<ExchangeRateParseException>(() => _parser.Parse(html));
    }
}
