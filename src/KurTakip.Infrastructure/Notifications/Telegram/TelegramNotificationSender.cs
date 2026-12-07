using System.Net.Http.Json;
using System.Text.Json.Serialization;
using KurTakip.Core.Abstractions;
using KurTakip.Core.Exceptions;
using Microsoft.Extensions.Options;

namespace KurTakip.Infrastructure.Notifications.Telegram;

/// <summary>
/// Telegram Bot API (sendMessage) ile bildirim gönderir.
/// </summary>
/// <remarks>
/// Bot token'ı istek adresinin bir parçasıdır; bu yüzden bu HttpClient'ın tüm loglayıcıları kaldırılmıştır
/// ve hata mesajlarına adres/token yazılmaz.
/// </remarks>
public sealed class TelegramNotificationSender(HttpClient httpClient, IOptions<TelegramSettings> options) : INotificationSender
{
    private readonly TelegramSettings _settings = options?.Value ?? throw new ArgumentNullException(nameof(options));

    public bool IsEnabled => _settings.Enabled;

    public async Task SendAsync(string htmlMessage, CancellationToken cancellationToken)
    {
        if (!IsEnabled)
        {
            return;
        }

        var request = new SendMessageRequest(_settings.ChatId, htmlMessage, "HTML", DisableWebPagePreview: true);

        HttpResponseMessage response;
        try
        {
            // "./" öneki şart: token "123:AA..." biçiminde olduğundan "bot123:..." tek başına
            // "bot123" şemalı mutlak bir URI olarak yorumlanır ve BaseAddress'e eklenmez.
            var requestUri = new Uri($"./bot{_settings.BotToken}/sendMessage", UriKind.Relative);
            response = await httpClient
                .PostAsJsonAsync(requestUri, request, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new NotificationException($"Telegram'a bağlanılamadı ({ex.HttpRequestError}).");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NotificationException($"Telegram isteği {_settings.RequestTimeoutSeconds} saniyede zaman aşımına uğradı.");
        }

        using (response)
        {
            var result = await ReadResultAsync(response, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || result?.Ok != true)
            {
                throw new NotificationException(
                    $"Telegram mesajı gönderilemedi. HTTP {(int)response.StatusCode}: {result?.Description ?? response.ReasonPhrase}");
            }
        }
    }

    private static async Task<TelegramResult?> ReadResultAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<TelegramResult>(cancellationToken).ConfigureAwait(false);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private sealed record SendMessageRequest(
        [property: JsonPropertyName("chat_id")] string ChatId,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("parse_mode")] string ParseMode,
        [property: JsonPropertyName("disable_web_page_preview")] bool DisableWebPagePreview);

    private sealed record TelegramResult(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("description")] string? Description);
}
