namespace KurTakip.Core.Entities;

/// <summary>
/// Para birimi / kıymetli maden tanımı (USD, EUR, XAU ...).
/// Bankadan bilinmeyen bir kod geldiğinde pasif olarak otomatik eklenir.
/// </summary>
public class Currency
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 150;

    public int Id { get; set; }

    /// <summary>ISO benzeri para birimi kodu (örn. USD, XAU). Benzersizdir.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    /// <summary>Kaydın oluşturulma zamanı (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Sadece aktif para birimlerinin kurları kaydedilir.</summary>
    public bool IsActive { get; set; }

    public ICollection<CurrencyRate> Rates { get; } = [];
}
