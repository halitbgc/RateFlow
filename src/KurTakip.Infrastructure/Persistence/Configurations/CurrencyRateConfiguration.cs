using KurTakip.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurTakip.Infrastructure.Persistence.Configurations;

internal sealed class CurrencyRateConfiguration : IEntityTypeConfiguration<CurrencyRate>
{
    public void Configure(EntityTypeBuilder<CurrencyRate> builder)
    {
        builder.ToTable("CurrencyRate");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.BankCode).HasMaxLength(BankSyncHistory.BankCodeMaxLength).IsRequired();
        builder.Property(x => x.BankBuy).HasPrecision(18, 6);
        builder.Property(x => x.BankSell).HasPrecision(18, 6);
        builder.Property(x => x.ChangeRate).HasPrecision(10, 4);
        builder.Property(x => x.BankUpdateDate).HasColumnType("datetimeoffset");
        builder.Property(x => x.CreatedAt).HasColumnType("datetimeoffset");

        builder.HasOne(x => x.Currency)
            .WithMany(x => x.Rates)
            .HasForeignKey(x => x.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        // Aynı banka güncellemesinde aynı para birimi ikinci kez kaydedilemez.
        // Sütun sırası "bir para biriminin bankadaki geçmişi / son kuru" sorgularını da karşılar.
        builder.HasIndex(x => new { x.CurrencyId, x.BankCode, x.BankUpdateDate })
            .IsUnique()
            .HasDatabaseName("UX_CurrencyRate_Currency_Bank_UpdateDate");

        // Bir bankanın belirli bir snapshot'ını / en güncel snapshot'ını bulmak için.
        builder.HasIndex(x => new { x.BankCode, x.BankUpdateDate })
            .HasDatabaseName("IX_CurrencyRate_Bank_UpdateDate");
    }
}
