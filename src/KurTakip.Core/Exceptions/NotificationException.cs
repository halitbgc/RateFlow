namespace KurTakip.Core.Exceptions;

/// <summary>Bildirim gönderilemedi. Mesajı gizli bilgi (token vb.) içermez.</summary>
public class NotificationException : ExchangeRateException
{
    public NotificationException()
    {
    }

    public NotificationException(string message)
        : base(message)
    {
    }

    public NotificationException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
