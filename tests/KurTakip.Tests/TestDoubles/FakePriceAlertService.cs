using KurTakip.Core.Abstractions;
using KurTakip.Core.Models;

namespace KurTakip.Tests.TestDoubles;

internal sealed class FakePriceAlertService : IPriceAlertService
{
    public static readonly FakePriceAlertService None = new();

    public List<ExchangeRateResponse> Evaluated { get; } = [];

    public Exception? Exception { get; set; }

    public Task EvaluateAsync(ExchangeRateResponse snapshot, CancellationToken cancellationToken)
    {
        Evaluated.Add(snapshot);
        return Exception is null ? Task.CompletedTask : Task.FromException(Exception);
    }
}
