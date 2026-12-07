using System.ComponentModel.DataAnnotations;
using KurTakip.Infrastructure.Configuration;

namespace KurTakip.Infrastructure.Banks.DunyaKatilim;

/// <summary>"ExchangeRateSettings:Banks:DunyaKatilim" bölümü.</summary>
public sealed class DunyaKatilimOptions : BankEndpointOptions
{
    public const string SectionName = $"{ExchangeRateSettings.SectionName}:Banks:DunyaKatilim";

    /// <summary>
    /// Bankanın "Son Güncelleme" saatinin yorumlanacağı saat dilimi (IANA veya Windows kimliği).
    /// </summary>
    [Required]
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
}
