using KurTakip.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurTakip.Infrastructure.Persistence.Configurations;

internal sealed class CurrencyConfiguration : IEntityTypeConfiguration<Currency>
{
    private static readonly DateTime SeedDate = new(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc);

    public void Configure(EntityTypeBuilder<Currency> builder)
    {
        builder.ToTable("Currency");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(Currency.CodeMaxLength).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(Currency.NameMaxLength).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnType("datetime2");
        builder.Property(x => x.IsActive);

        builder.HasIndex(x => x.Code).IsUnique();

        // Başlangıçta kurları kaydedilecek aktif para birimleri.
        // Diğerleri bankadan ilk geldiklerinde pasif olarak eklenir.
        builder.HasData(
            new Currency { Id = 1, Code = "USD", Name = "Amerikan doları", CreatedAt = SeedDate, IsActive = true },
            new Currency { Id = 2, Code = "EUR", Name = "Euro", CreatedAt = SeedDate, IsActive = true },
            new Currency { Id = 3, Code = "GBP", Name = "İngiliz sterlini", CreatedAt = SeedDate, IsActive = true },
            new Currency { Id = 4, Code = "XAU", Name = "Altın", CreatedAt = SeedDate, IsActive = true },
            new Currency { Id = 5, Code = "XAG", Name = "Gümüş", CreatedAt = SeedDate, IsActive = true });
    }
}
