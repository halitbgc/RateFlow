using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace KurTakip.Infrastructure.Notifications.Telegram;

/// <summary>
/// "Notifications:Telegram" bölümü. BotToken ve ChatId gizli bilgidir: kaynak koda / appsettings.json'a yazılmaz,
/// user-secrets veya ortam değişkeni (Notifications__Telegram__BotToken) ile verilir.
/// </summary>
public sealed partial class TelegramSettings : IValidatableObject
{
    public const string SectionName = "Notifications:Telegram";

    public bool Enabled { get; set; }

    /// <summary>BotFather'ın verdiği token: "123456789:AA...".</summary>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>Mesajın gönderileceği sohbet (kullanıcı, grup veya kanal) kimliği.</summary>
    public string ChatId { get; set; } = string.Empty;

    [Required]
    [Url]
    public string ApiBaseUrl { get; set; } = "https://api.telegram.org";

    [Range(1, 120)]
    public int RequestTimeoutSeconds { get; set; } = 15;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled)
        {
            yield break;
        }

        if (!BotTokenRegex().IsMatch(BotToken))
        {
            // Token değeri hata mesajına yazılmaz.
            yield return new ValidationResult(
                "Telegram BotToken geçersiz veya boş. BotFather'ın verdiği '123456789:AA...' biçiminde olmalı.",
                [nameof(BotToken)]);
        }

        if (string.IsNullOrWhiteSpace(ChatId))
        {
            yield return new ValidationResult("Telegram ChatId boş.", [nameof(ChatId)]);
        }
    }

    [GeneratedRegex(@"^\d{5,}:[A-Za-z0-9_-]{30,}$")]
    private static partial Regex BotTokenRegex();
}
