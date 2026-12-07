using KurTakip.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurTakip.Infrastructure.Persistence.Configurations;

internal sealed class BankSyncHistoryConfiguration : IEntityTypeConfiguration<BankSyncHistory>
{
    public void Configure(EntityTypeBuilder<BankSyncHistory> builder)
    {
        builder.ToTable("BankSyncHistory");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.BankCode).HasMaxLength(BankSyncHistory.BankCodeMaxLength).IsRequired();
        builder.Property(x => x.LastUpdateDate).HasColumnType("datetimeoffset");
        builder.Property(x => x.FetchedAt).HasColumnType("datetimeoffset");
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(BankSyncHistory.StatusMaxLength)
            .IsRequired();
        builder.Property(x => x.ErrorMessage).HasMaxLength(BankSyncHistory.ErrorMessageMaxLength);

        // "Bankanın son başarılı güncelleme tarihi" sorgusu için:
        // WHERE BankCode = @b AND Status = 'Success' ORDER BY LastUpdateDate DESC
        builder.HasIndex(x => new { x.BankCode, x.Status, x.LastUpdateDate })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_BankSyncHistory_Bank_Status_LastUpdate");

        // Senkronizasyon geçmişini zamana göre listelemek için.
        builder.HasIndex(x => new { x.BankCode, x.FetchedAt })
            .IsDescending(false, true)
            .HasDatabaseName("IX_BankSyncHistory_Bank_FetchedAt");
    }
}
