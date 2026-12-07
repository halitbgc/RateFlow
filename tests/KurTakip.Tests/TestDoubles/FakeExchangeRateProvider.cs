using KurTakip.Core.Abstractions;
using KurTakip.Core.Models;

namespace KurTakip.Tests.TestDoubles;

internal sealed class FakeExchangeRateProvider(string bankCode, Func<CancellationToken, Task<ExchangeRateResponse>> getRates) : IExchangeRateProvider
{
    public string BankCode { get; } = bankCode;

    public int CallCount { get; private set; }

    public static FakeExchangeRateProvider Returning(ExchangeRateResponse response) =>
        new(response.BankCode, _ => Task.FromResult(response));

    public static FakeExchangeRateProvider Throwing(string bankCode, Exception exception) =>
        new(bankCode, _ => Task.FromException<ExchangeRateResponse>(exception));

    public Task<ExchangeRateResponse> GetRatesAsync(CancellationToken cancellationToken)
    {
        CallCount++;
        return getRates(cancellationToken);
    }
}
