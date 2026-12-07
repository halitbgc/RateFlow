using KurTakip.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurTakip.Infrastructure.Persistence.Configurations;

internal sealed class PriceAlertNotificationConfiguration : IEntityTypeConfiguration<PriceAlertNotification>
{
    public void Configure(EntityTypeBuilder<PriceAlertNotification> builder)
    {
        builder.ToTable("PriceAlertNotification");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.BankCode).HasMaxLength(BankSyncHistory.BankCodeMaxLength).IsRequired();
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(x => x.AlertDate).HasColumnType("date");
        builder.Property(x => x.ThresholdPercent).HasPrecision(9, 4);
        builder.Property(x => x.ReferencePrice).HasPrecision(18, 6);
        builder.Property(x => x.Price).HasPrecision(18, 6);
        builder.Property(x => x.ChangePercent).HasPrecision(9, 4);
        builder.Property(x => x.ReferenceDate).HasColumnType("datetimeoffset");
        builder.Property(x => x.PriceDate).HasColumnType("datetimeoffset");
        builder.Property(x => x.SentAt).HasColumnType("datetimeoffset");

        builder.HasOne(x => x.Currency)
            .WithMany()
            .HasForeignKey(x => x.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        // Aynı banka / para birimi / yön için günde en fazla bir bildirim.
        builder.HasIndex(x => new { x.BankCode, x.CurrencyId, x.Direction, x.AlertDate })
            .IsUnique()
            .HasDatabaseName("UX_PriceAlertNotification_Bank_Currency_Direction_Date");
    }
}
