using KurTakip.Core.Abstractions;
using KurTakip.Core.Services;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using KurTakip.Infrastructure.Configuration;
using KurTakip.Infrastructure.Notifications;
using KurTakip.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KurTakip.Infrastructure;

/// <summary>
/// Infrastructure servislerinin DI kayıtları. Worker ve ileride eklenecek Web API aynı kaydı kullanır.
/// </summary>
public static class DependencyInjection
{
    /// <summary>appsettings.json içindeki ConnectionStrings anahtarı.</summary>
    public const string ConnectionStringName = "ExchangeRateDb";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<ExchangeRateSettings>()
            .Bind(configuration.GetSection(ExchangeRateSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);

        AddPersistence(services, configuration);

        // DbContext scoped olduğu için repository ve sync servisi de scoped'dır;
        // worker her senkronizasyon turu için yeni bir scope açar.
        services.AddScoped<IExchangeRateRepository, ExchangeRateRepository>();
        services.AddScoped<IExchangeRateSyncService, ExchangeRateSyncService>();

        services.AddPriceAlerts(configuration);

        // Banka entegrasyonları. Yeni banka: kendi Add<Banka>() metodu buraya eklenir.
        services.AddDunyaKatilim(configuration);

        return services;
    }

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"'ConnectionStrings:{ConnectionStringName}' yapılandırılmamış. " +
                "Geliştirme ortamında 'dotnet user-secrets', sunucuda ortam değişkeni kullanın.");
        }

        services.AddDbContext<ExchangeRateDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null)));
    }
}
