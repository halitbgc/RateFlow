using KurTakip.Core.Entities;
using KurTakip.Core.Models;

namespace KurTakip.Core.Validation;

/// <summary>
/// Kaydetmeden önce bir snapshot'ın bütününü doğrular. Tek bir hata bile tüm snapshot'ı geçersiz kılar
/// (kısmi kayıt yapılmaz).
/// </summary>
public static class ExchangeRateResponseValidator
{
    /// <summary>decimal(18,6) sütununa sığabilecek en büyük değer (hariç).</summary>
    internal const decimal MaxPrice = 1_000_000_000_000m;

    /// <summary>decimal(10,4) sütununa sığabilecek en büyük mutlak değer (hariç).</summary>
    internal const decimal MaxChangeRate = 1_000_000m;

    /// <summary>Hataları döndürür; boş liste geçerli demektir.</summary>
    public static IReadOnlyList<string> Validate(ExchangeRateResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(response.BankCode))
        {
            errors.Add("Banka kodu boş.");
        }

        if (response.BankUpdateDate == default)
        {
            errors.Add("Bankanın son güncelleme tarihi boş.");
        }

        if (response.Rates is null || response.Rates.Count == 0)
        {
            errors.Add("Hiç para birimi ayrıştırılamadı.");
            return errors;
        }

        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < response.Rates.Count; i++)
        {
            ValidateRate(response.Rates[i], i + 1, seenCodes, errors);
        }

        return errors;
    }

    private static void ValidateRate(ExchangeRateItem rate, int rowNumber, HashSet<string> seenCodes, List<string> errors)
    {
        var label = string.IsNullOrWhiteSpace(rate.CurrencyCode) ? $"Satır {rowNumber}" : rate.CurrencyCode;

        if (string.IsNullOrWhiteSpace(rate.CurrencyCode))
        {
            errors.Add($"{label}: Para birimi kodu boş.");
        }
        else
        {
            if (rate.CurrencyCode.Length > Currency.CodeMaxLength)
            {
                errors.Add($"{label}: Para birimi kodu {Currency.CodeMaxLength} karakterden uzun.");
            }

            if (!seenCodes.Add(rate.CurrencyCode))
            {
                errors.Add($"{label}: Para birimi aynı snapshot içinde birden fazla kez geldi.");
            }
        }

        if (string.IsNullOrWhiteSpace(rate.CurrencyName))
        {
            errors.Add($"{label}: Para birimi adı boş.");
        }
        else if (rate.CurrencyName.Length > Currency.NameMaxLength)
        {
            errors.Add($"{label}: Para birimi adı {Currency.NameMaxLength} karakterden uzun.");
        }

        ValidatePrice(rate.BankBuy, "alış", label, errors);
        ValidatePrice(rate.BankSell, "satış", label, errors);

        if (Math.Abs(rate.ChangeRate) >= MaxChangeRate)
        {
            errors.Add($"{label}: Değişim oranı izin verilen aralığın dışında ({rate.ChangeRate}).");
        }
    }

    private static void ValidatePrice(decimal value, string field, string label, List<string> errors)
    {
        if (value < 0)
        {
            errors.Add($"{label}: {field} fiyatı negatif olamaz ({value}).");
        }
        else if (value >= MaxPrice)
        {
            errors.Add($"{label}: {field} fiyatı izin verilen aralığın dışında ({value}).");
        }
    }
}
