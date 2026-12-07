using KurTakip.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KurTakip.Infrastructure.Persistence;

public class ExchangeRateDbContext(DbContextOptions<ExchangeRateDbContext> options) : DbContext(options)
{
    public DbSet<Currency> Currencies => Set<Currency>();

    public DbSet<CurrencyRate> CurrencyRates => Set<CurrencyRate>();

    public DbSet<BankSyncHistory> BankSyncHistories => Set<BankSyncHistory>();

    public DbSet<PriceAlertNotification> PriceAlertNotifications => Set<PriceAlertNotification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ExchangeRateDbContext).Assembly);
    }
}
