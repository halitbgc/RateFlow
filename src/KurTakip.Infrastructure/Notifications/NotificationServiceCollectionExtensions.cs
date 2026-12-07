using KurTakip.Core.Abstractions;
using KurTakip.Core.Alerts;
using KurTakip.Infrastructure.Notifications.Telegram;
using KurTakip.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KurTakip.Infrastructure.Notifications;

/// <summary>Bildirim kanalı ve fiyat alarmı kayıtları.</summary>
public static class NotificationServiceCollectionExtensions
{
    public static IServiceCollection AddPriceAlerts(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<PriceAlertSettings>()
            .Bind(configuration.GetSection(PriceAlertSettings.SectionName))
            .ValidateDataAnnotations()
            .Validate(s => s.Rules.All(r => !string.IsNullOrWhiteSpace(r.BankCode) && !string.IsNullOrWhiteSpace(r.CurrencyCode) && r.ThresholdPercent > 0),
                "PriceAlertSettings:Rules içinde BankCode/CurrencyCode boş veya ThresholdPercent sıfır olan kural var.")
            .ValidateOnStart();

        services.AddOptions<TelegramSettings>()
            .Bind(configuration.GetSection(TelegramSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<INotificationSender, TelegramNotificationSender>((sp, client) =>
            {
                var settings = sp.GetRequiredService<IOptions<TelegramSettings>>().Value;
                client.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/");
                client.Timeout = TimeSpan.FromSeconds(settings.RequestTimeoutSeconds);
            })
            // İstek adresi bot token'ı içerir: HttpClient'ın kendi istek loglarını tamamen kapat.
            .RemoveAllLoggers();

        services.AddScoped<IPriceAlertRepository, PriceAlertRepository>();
        services.AddScoped<IPriceAlertService, PriceAlertService>();

        return services;
    }
}
