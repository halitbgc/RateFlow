using KurTakip.Core.Models;
using KurTakip.Core.Validation;
using KurTakip.Tests.TestDoubles;

namespace KurTakip.Tests.Validation;

public class ExchangeRateResponseValidatorTests
{
    private static readonly DateTimeOffset UpdateDate = TestData.BankTime(9, 37, 40);

    private static ExchangeRateItem Usd(decimal buy = 50.88m, decimal sell = 51.06m, decimal change = 0.21m, string code = "USD", string name = "Amerikan doları") =>
        new(code, name, buy, sell, change);

    [Fact]
    public void Validate_ValidResponse_ReturnsNoErrors()
    {
        Assert.Empty(ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate)));
    }

    [Fact]
    public void Validate_NegativeChangeRate_IsAllowed()
    {
        Assert.Empty(ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(change: -3.5m))));
    }

    [Fact]
    public void Validate_ZeroPrices_AreAllowed()
    {
        Assert.Empty(ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(buy: 0, sell: 0))));
    }

    [Fact]
    public void Validate_NoRates_ReturnsError()
    {
        var response = TestData.Response(UpdateDate) with { Rates = [] };

        Assert.Contains(ExchangeRateResponseValidator.Validate(response), e => e.Contains("Hiç para birimi", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyCurrencyCode_ReturnsError(string code)
    {
        var errors = ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(code: code)));

        Assert.Contains(errors, e => e.Contains("kodu boş", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_EmptyCurrencyName_ReturnsError()
    {
        var errors = ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(name: " ")));

        Assert.Contains(errors, e => e.Contains("adı boş", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_NegativeBuyPrice_ReturnsError()
    {
        var errors = ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(buy: -1m)));

        Assert.Contains(errors, e => e.Contains("alış fiyatı negatif", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_NegativeSellPrice_ReturnsError()
    {
        var errors = ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(sell: -0.0001m)));

        Assert.Contains(errors, e => e.Contains("satış fiyatı negatif", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_DuplicateCurrencyInSnapshot_ReturnsError()
    {
        var errors = ExchangeRateResponseValidator.Validate(TestData.Response(UpdateDate, Usd(), Usd(code: "usd", buy: 51m)));

        Assert.Contains(errors, e => e.Contains("birden fazla kez", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ValuesExceedingColumnPrecision_ReturnsErrors()
    {
        var errors = ExchangeRateResponseValidator.Validate(
            TestData.Response(UpdateDate, Usd(buy: 1_000_000_000_000m, change: 1_000_000m)));

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void Validate_TooLongCodeOrName_ReturnsErrors()
    {
        var errors = ExchangeRateResponseValidator.Validate(
            TestData.Response(UpdateDate, Usd(code: "ABCDEFGHIJK", name: new string('a', 151))));

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void Validate_MissingBankCodeOrUpdateDate_ReturnsErrors()
    {
        var response = TestData.Response(UpdateDate) with { BankCode = "", BankUpdateDate = default };

        Assert.Equal(2, ExchangeRateResponseValidator.Validate(response).Count);
    }
}
