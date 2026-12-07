using System.ComponentModel.DataAnnotations;

namespace KurTakip.Core.Alerts;

/// <summary>appsettings.json içindeki "PriceAlertSettings" bölümü.</summary>
public sealed class PriceAlertSettings
{
    public const string SectionName = "PriceAlertSettings";

    public bool Enabled { get; set; } = true;

    /// <summary>"Bugün" ve "dünün son kaydı" sınırının belirlendiği saat dilimi.</summary>
    [Required]
    public string TimeZoneId { get; set; } = "Europe/Istanbul";

    public IList<PriceAlertRule> Rules { get; } = [];
}

/// <summary>
/// Bir para biriminin fiyatı, önceki günün son kaydına göre eşik yüzdesi kadar
/// yükselir veya düşerse bildirim gönderen kural.
/// </summary>
public sealed class PriceAlertRule
{
    [Required]
    public string BankCode { get; set; } = string.Empty;

    [Required]
    public string CurrencyCode { get; set; } = string.Empty;

    /// <summary>Eşik yüzdesi; 2 → +%2 ve -%2.</summary>
    [Range(0.01, 1000)]
    public decimal ThresholdPercent { get; set; } = 2m;

    /// <summary>Karşılaştırmada kullanılacak fiyat.</summary>
    public AlertPriceType PriceType { get; set; } = AlertPriceType.Sell;
}

public enum AlertPriceType
{
    /// <summary>Banka satış fiyatı (müşterinin alırken ödediği).</summary>
    Sell,

    /// <summary>Banka alış fiyatı (müşterinin satarken aldığı).</summary>
    Buy,

    /// <summary>Alış ve satışın ortalaması.</summary>
    Mid,
}
