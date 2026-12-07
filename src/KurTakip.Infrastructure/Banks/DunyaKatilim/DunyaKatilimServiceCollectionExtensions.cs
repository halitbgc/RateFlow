using System.Net;
using KurTakip.Core.Abstractions;
using KurTakip.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KurTakip.Infrastructure.Banks.DunyaKatilim;

/// <summary>Dünya Katılım entegrasyonunun DI kayıtları. Her banka kendi kayıt metodunu sağlar.</summary>
public static class DunyaKatilimServiceCollectionExtensions
{
    /// <summary>Bu bankaya ait keyed servislerin anahtarı.</summary>
    public const string ServiceKey = "DunyaKatilim";

    public static IServiceCollection AddDunyaKatilim(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(DunyaKatilimOptions.SectionName);
        services.AddOptions<DunyaKatilimOptions>()
            .Bind(section)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Bankaya özel parser; diğer bankaların parser'larıyla karışmaması için keyed kaydedilir.
        services.AddKeyedSingleton<IExchangeRateParser, DunyaKatilimHtmlParser>(ServiceKey);

        services.AddHttpClient<DunyaKatilimRateProvider>((sp, client) =>
            {
                var settings = sp.GetRequiredService<IOptions<ExchangeRateSettings>>().Value;
                client.Timeout = settings.RequestTimeout;
                client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent);
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // Banka cookie'leri saklanmaz; her istek durumsuzdur.
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            });

        if (section.GetValue(nameof(BankEndpointOptions.Enabled), defaultValue: true))
        {
            services.AddTransient<IExchangeRateProvider>(sp => sp.GetRequiredService<DunyaKatilimRateProvider>());
        }

        return services;
    }
}
