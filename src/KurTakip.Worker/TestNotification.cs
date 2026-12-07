using KurTakip.Core.Abstractions;

namespace KurTakip.Worker;

/// <summary>
/// "--send-test-notification" komutu: yapılandırılmış bildirim kanalına (Telegram) bir test mesajı gönderir.
/// Kurulumdan sonra token/chat id ayarlarını doğrulamak için kullanılır.
/// </summary>
internal static partial class TestNotification
{
    public static async Task<int> SendAsync(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(TestNotification).FullName!);
        var sender = services.GetRequiredService<INotificationSender>();

        if (!sender.IsEnabled)
        {
            LogDisabled(logger);
            return 2;
        }

        var now = DateTimeOffset.Now;
        var message = string.Join('\n',
            "✅ <b>KurTakip test bildirimi</b>",
            string.Empty,
            $"Bildirim kanalı çalışıyor. Gönderim: {now:dd.MM.yyyy HH:mm:ss}",
            $"Sunucu: {System.Net.WebUtility.HtmlEncode(Environment.MachineName)}");

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await sender.SendAsync(message, cts.Token).ConfigureAwait(false);
            LogSent(logger);
            return 0;
        }
        catch (Core.Exceptions.NotificationException ex)
        {
            LogFailed(logger, ex.Message);
            return 1;
        }
    }

    [LoggerMessage(EventId = 200, Level = LogLevel.Information, Message = "Test bildirimi gönderildi")]
    private static partial void LogSent(ILogger logger);

    [LoggerMessage(EventId = 201, Level = LogLevel.Error, Message = "Test bildirimi gönderilemedi: {Reason}")]
    private static partial void LogFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 202, Level = LogLevel.Warning,
        Message = "Bildirim kanalı kapalı (Notifications:Telegram:Enabled = false); test mesajı gönderilmedi")]
    private static partial void LogDisabled(ILogger logger);
}
