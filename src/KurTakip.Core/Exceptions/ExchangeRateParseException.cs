namespace KurTakip.Core.Exceptions;

/// <summary>Banka yanıtı beklenen yapıda değil veya ayrıştırılamadı.</summary>
public class ExchangeRateParseException : ExchangeRateException
{
    public ExchangeRateParseException()
    {
    }

    public ExchangeRateParseException(string message)
        : base(message)
    {
    }

    public ExchangeRateParseException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
