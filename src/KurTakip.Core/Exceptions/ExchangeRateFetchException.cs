namespace KurTakip.Core.Exceptions;

/// <summary>Banka verisi alınamadı (bağlantı hatası, zaman aşımı, başarısız HTTP durum kodu, boş yanıt).</summary>
public class ExchangeRateFetchException : ExchangeRateException
{
    public ExchangeRateFetchException()
    {
    }

    public ExchangeRateFetchException(string message)
        : base(message)
    {
    }

    public ExchangeRateFetchException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
