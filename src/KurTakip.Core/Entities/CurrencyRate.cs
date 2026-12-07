namespace KurTakip.Core.Entities;

/// <summary>
/// Bir bankanın belirli bir güncelleme anındaki (snapshot) kur kaydı.
/// Kayıtlar sadece eklenir; asla güncellenmez veya silinmez.
/// </summary>
public class CurrencyRate
{
    public long Id { get; set; }

    public int CurrencyId { get; set; }

    public Currency Currency { get; set; } = null!;

    public required string BankCode { get; set; }

    public decimal BankBuy { get; set; }

    public decimal BankSell { get; set; }

    /// <summary>Günlük değişim yüzdesi. Negatif olabilir.</summary>
    public decimal ChangeRate { get; set; }

    /// <summary>Bankanın yayınladığı "Son Güncelleme" zamanı (Türkiye saati, +03:00).</summary>
    public DateTimeOffset BankUpdateDate { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
