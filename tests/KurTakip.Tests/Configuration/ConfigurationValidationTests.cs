using KurTakip.Infrastructure;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using KurTakip.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KurTakip.Tests.Configuration;

public class ConfigurationValidationTests
{
    private static readonly Dictionary<string, string?> ValidSettings = new()
    {
        ["ConnectionStrings:ExchangeRateDb"] = "Server=unused;Database=unused;",
        ["ExchangeRateSettings:PollingIntervalSeconds"] = "10",
        ["ExchangeRateSettings:Banks:DunyaKatilim:BankCode"] = "DUNYA_KATILIM",
        ["ExchangeRateSettings:Banks:DunyaKatilim:BankUrl"] = "https://example.test/rates",
    };

    private static ServiceProvider Build(Action<Dictionary<string, string?>>? change = null)
    {
        var settings = new Dictionary<string, string?>(ValidSettings);
        change?.Invoke(settings);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();
    }

    [Fact]
    public void ValidConfiguration_BindsSettings()
    {
        using var services = Build();

        var settings = services.GetRequiredService<IOptions<ExchangeRateSettings>>().Value;
        var bank = services.GetRequiredService<IOptions<DunyaKatilimOptions>>().Value;

        Assert.True(settings.Enabled);
        Assert.Equal(TimeSpan.FromSeconds(10), settings.PollingInterval);
        Assert.Equal(TimeSpan.FromSeconds(30), settings.RequestTimeout);
        Assert.Equal("DUNYA_KATILIM", bank.BankCode);
        Assert.Equal("Europe/Istanbul", bank.TimeZoneId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void MissingConnectionString_FailsAtRegistration(string? value)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(s => s["ConnectionStrings:ExchangeRateDb"] = value));

        Assert.Contains("ExchangeRateDb", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ExchangeRateSettings:PollingIntervalSeconds", "0")]
    [InlineData("ExchangeRateSettings:RequestTimeoutSeconds", "0")]
    public void InvalidGlobalSettings_FailValidation(string key, string value)
    {
        using var services = Build(s => s[key] = value);

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<ExchangeRateSettings>>().Value);
    }

    [Theory]
    [InlineData("ExchangeRateSettings:Banks:DunyaKatilim:BankCode", "")]
    [InlineData("ExchangeRateSettings:Banks:DunyaKatilim:BankUrl", "not-a-url")]
    public void InvalidBankSettings_FailValidation(string key, string value)
    {
        using var services = Build(s => s[key] = value);

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<DunyaKatilimOptions>>().Value);
    }
}
