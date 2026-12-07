using KurTakip.Core.Models;

namespace KurTakip.Tests.TestDoubles;

internal static class TestData
{
    public const string BankCode = "DUNYA_KATILIM";

    public static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public static DateTimeOffset BankTime(int hour, int minute, int second) =>
        new(2026, 12, 7, hour, minute, second, TurkeyOffset);

    public static ExchangeRateResponse Response(DateTimeOffset bankUpdateDate, params ExchangeRateItem[] rates) => new()
    {
        BankCode = BankCode,
        BankUpdateDate = bankUpdateDate,
        FetchedAt = bankUpdateDate.AddSeconds(5),
        Rates = rates.Length > 0
            ? rates
            :
            [
                new("USD", "Amerikan doları", 50.8806m, 51.0666m, 0.21m),
                new("EUR", "Euro", 55.1260m, 55.2990m, 0.29m),
                new("XAU", "Altın", 6134.0089m, 6181.7092m, -0.20m),
            ],
    };
}
