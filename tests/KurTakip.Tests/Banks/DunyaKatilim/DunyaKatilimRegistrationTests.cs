using KurTakip.Core.Abstractions;
using KurTakip.Infrastructure;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KurTakip.Tests.Banks.DunyaKatilim;

public class DunyaKatilimRegistrationTests
{
    private static ServiceProvider BuildProvider(bool bankEnabled)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ExchangeRateDb"] = "Server=unused;Database=unused;",
                ["ExchangeRateSettings:RequestTimeoutSeconds"] = "7",
                ["ExchangeRateSettings:Banks:DunyaKatilim:Enabled"] = bankEnabled.ToString(),
                ["ExchangeRateSettings:Banks:DunyaKatilim:BankCode"] = "DUNYA_KATILIM",
                ["ExchangeRateSettings:Banks:DunyaKatilim:BankUrl"] = "https://example.test/rates",
            })
            .Build();

        return new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(configuration)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void AddInfrastructure_EnabledBank_ResolvesProviderWithBankCode()
    {
        using var services = BuildProvider(bankEnabled: true);

        var provider = Assert.Single(services.GetServices<IExchangeRateProvider>());

        Assert.IsType<DunyaKatilimRateProvider>(provider);
        Assert.Equal("DUNYA_KATILIM", provider.BankCode);
    }

    [Fact]
    public void AddInfrastructure_DisabledBank_DoesNotRegisterProvider()
    {
        using var services = BuildProvider(bankEnabled: false);

        Assert.Empty(services.GetServices<IExchangeRateProvider>());
    }
}
