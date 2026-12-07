namespace KurTakip.Core.Exceptions;

/// <summary>Ayrıştırılan kur verisi iş kurallarını sağlamıyor; hiçbir kayıt yapılmaz.</summary>
public class ExchangeRateValidationException : ExchangeRateException
{
    public ExchangeRateValidationException()
    {
    }

    public ExchangeRateValidationException(string message)
        : base(message)
    {
    }

    public ExchangeRateValidationException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public ExchangeRateValidationException(IReadOnlyList<string> errors)
        : base($"Kur verisi doğrulanamadı ({errors?.Count ?? 0} hata): {string.Join(" | ", errors ?? [])}")
    {
        Errors = errors ?? [];
    }

    public IReadOnlyList<string> Errors { get; } = [];
}
