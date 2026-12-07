using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using KurTakip.Core.Exceptions;
using KurTakip.Infrastructure.Notifications.Telegram;
using KurTakip.Tests.TestDoubles;
using Microsoft.Extensions.Options;

namespace KurTakip.Tests.Notifications;

public class TelegramNotificationSenderTests
{
    // Test için uydurulmuş, gerçek olmayan token.
    private const string Token = "123456789:TEST_token_abcdefghijklmnopqrstuvwxyz";

    private static TelegramNotificationSender CreateSender(StubHttpMessageHandler handler, bool enabled = true)
    {
        var settings = new TelegramSettings { Enabled = enabled, BotToken = Token, ChatId = "987654" };
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.telegram.test/") };
        return new TelegramNotificationSender(client, Options.Create(settings));
    }

    [Fact]
    public async Task SendAsync_PostsHtmlMessageToSendMessage()
    {
        string? body = null;
        var handler = new StubHttpMessageHandler(async (request, ct) =>
        {
            body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true,\"result\":{}}") };
        });

        await CreateSender(handler).SendAsync("<b>Altın</b> %2,10 yükseldi", CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal($"https://api.telegram.test/bot{Token}/sendMessage", handler.LastRequest.RequestUri!.ToString());
        using var json = JsonDocument.Parse(body!);
        Assert.Equal("987654", json.RootElement.GetProperty("chat_id").GetString());
        Assert.Equal("HTML", json.RootElement.GetProperty("parse_mode").GetString());
        Assert.Equal("<b>Altın</b> %2,10 yükseldi", json.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task SendAsync_Disabled_DoesNotCallApi()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, "{\"ok\":true}");

        await CreateSender(handler, enabled: false).SendAsync("x", CancellationToken.None);

        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"ok\":false,\"error_code\":401,\"description\":\"Unauthorized\"}", "Unauthorized")]
    [InlineData(HttpStatusCode.BadRequest, "{\"ok\":false,\"error_code\":400,\"description\":\"Bad Request: chat not found\"}", "chat not found")]
    [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>", "502")]
    public async Task SendAsync_ApiError_ThrowsWithoutLeakingToken(HttpStatusCode status, string response, string expected)
    {
        var sender = CreateSender(StubHttpMessageHandler.Returning(status, response));

        var ex = await Assert.ThrowsAsync<NotificationException>(() => sender.SendAsync("x", CancellationToken.None));

        Assert.Contains(expected, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_NetworkError_ThrowsWithoutLeakingToken()
    {
        var sender = CreateSender(StubHttpMessageHandler.Throwing(new HttpRequestException($"failed https://api.telegram.test/bot{Token}/sendMessage")));

        var ex = await Assert.ThrowsAsync<NotificationException>(() => sender.SendAsync("x", CancellationToken.None));

        Assert.DoesNotContain(Token, ex.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "", "", true)]
    [InlineData(true, Token, "987654", true)]
    [InlineData(true, "70735940-D7F4-4338-9D59-7AA7A0DF9245", "987654", false)]
    [InlineData(true, "", "987654", false)]
    [InlineData(true, Token, "", false)]
    public void Settings_ValidateTokenAndChatIdOnlyWhenEnabled(bool enabled, string token, string chatId, bool expectedValid)
    {
        var settings = new TelegramSettings { Enabled = enabled, BotToken = token, ChatId = chatId };
        var results = new List<ValidationResult>();

        var valid = Validator.TryValidateObject(settings, new ValidationContext(settings), results, validateAllProperties: true);

        Assert.Equal(expectedValid, valid);
        Assert.All(results, r => Assert.DoesNotContain(token.Length > 0 ? token : "\0", r.ErrorMessage!, StringComparison.Ordinal));
    }
}
