namespace KurTakip.Core.Entities;

/// <summary>
/// Gönderilmiş bir fiyat alarmı. Aynı banka/para birimi/yön için günde (Türkiye tarihi) en fazla bir kayıt olabilir;
/// böylece uygulama yeniden başlasa da aynı gün aynı bildirim tekrar gönderilmez.
/// </summary>
public class PriceAlertNotification
{
    public long Id { get; set; }

    public required string BankCode { get; set; }

    public int CurrencyId { get; set; }

    public Currency Currency { get; set; } = null!;

    public AlertDirection Direction { get; set; }

    /// <summary>Alarmın ait olduğu gün (bankanın yerel tarihi).</summary>
    public DateOnly AlertDate { get; set; }

    /// <summary>Kuraldaki eşik yüzdesi (örn. 2).</summary>
    public decimal ThresholdPercent { get; set; }

    /// <summary>Önceki günün son kaydındaki fiyat.</summary>
    public decimal ReferencePrice { get; set; }

    public DateTimeOffset ReferenceDate { get; set; }

    /// <summary>Alarmı tetikleyen güncel fiyat.</summary>
    public decimal Price { get; set; }

    public DateTimeOffset PriceDate { get; set; }

    /// <summary>Referansa göre yüzde değişim (negatif olabilir).</summary>
    public decimal ChangePercent { get; set; }

    public DateTimeOffset SentAt { get; set; }
}
