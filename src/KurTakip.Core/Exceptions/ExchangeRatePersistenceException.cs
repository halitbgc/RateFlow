namespace KurTakip.Core.Exceptions;

/// <summary>Kur verisi veritabanına kaydedilemedi; transaction geri alındı.</summary>
public class ExchangeRatePersistenceException : ExchangeRateException
{
    public ExchangeRatePersistenceException()
    {
    }

    public ExchangeRatePersistenceException(string message)
        : base(message)
    {
    }

    public ExchangeRatePersistenceException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Hata, aynı snapshot'ın zaten kayıtlı olmasından (benzersiz indeks ihlali) kaynaklanıyorsa true.</summary>
    public bool IsDuplicateSnapshot { get; init; }
}
