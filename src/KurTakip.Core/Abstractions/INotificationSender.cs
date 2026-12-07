namespace KurTakip.Core.Abstractions;

/// <summary>Kullanıcıya bildirim gönderen kanal (Telegram vb.).</summary>
public interface INotificationSender
{
    /// <summary>Kanal yapılandırılmış ve açık mı.</summary>
    bool IsEnabled { get; }

    /// <summary>HTML biçimli mesaj gönderir.</summary>
    /// <exception cref="Exceptions.NotificationException">Mesaj gönderilemediğinde.</exception>
    Task SendAsync(string htmlMessage, CancellationToken cancellationToken);
}
