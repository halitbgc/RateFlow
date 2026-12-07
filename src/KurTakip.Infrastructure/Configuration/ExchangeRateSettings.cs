using System.ComponentModel.DataAnnotations;

namespace KurTakip.Infrastructure.Configuration;

/// <summary>appsettings.json içindeki "ExchangeRateSettings" bölümü: tüm bankalar için ortak ayarlar.</summary>
public sealed class ExchangeRateSettings
{
    public const string SectionName = "ExchangeRateSettings";

    /// <summary>False ise worker hiçbir senkronizasyon yapmaz.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>İki kontrol arasındaki süre (saniye).</summary>
    [Range(1, 86_400)]
    public int PollingIntervalSeconds { get; set; } = 10;

    /// <summary>Banka HTTP isteği zaman aşımı (saniye).</summary>
    [Range(1, 300)]
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>Bankalara gönderilen User-Agent değeri.</summary>
    [Required]
    public string UserAgent { get; set; } = "KurTakip/1.0";

    public TimeSpan PollingInterval => TimeSpan.FromSeconds(PollingIntervalSeconds);

    public TimeSpan RequestTimeout => TimeSpan.FromSeconds(RequestTimeoutSeconds);
}
