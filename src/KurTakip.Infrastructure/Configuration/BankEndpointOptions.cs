using System.ComponentModel.DataAnnotations;
using KurTakip.Core.Entities;

namespace KurTakip.Infrastructure.Configuration;

/// <summary>Bir banka entegrasyonunun ayarları. Her banka bu sınıftan türeyen kendi seçenek tipini kullanır.</summary>
public abstract class BankEndpointOptions
{
    /// <summary>False ise banka senkronizasyona dahil edilmez.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Veritabanında bankanın verilerini ayıran kod.</summary>
    [Required]
    [MaxLength(BankSyncHistory.BankCodeMaxLength)]
    public string BankCode { get; set; } = string.Empty;

    [Required]
    [Url]
    public string BankUrl { get; set; } = string.Empty;
}
