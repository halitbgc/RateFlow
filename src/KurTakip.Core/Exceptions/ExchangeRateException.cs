namespace KurTakip.Core.Exceptions;

/// <summary>Kur senkronizasyonundaki beklenen (iş akışına ait) hataların ortak tipi.</summary>
public class ExchangeRateException : Exception
{
    public ExchangeRateException()
    {
    }

    public ExchangeRateException(string message)
        : base(message)
    {
    }

    public ExchangeRateException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
