using KurTakip.Core.Abstractions;
using KurTakip.Core.Models;

namespace KurTakip.Tests.TestDoubles;

/// <summary>Sync servisi testleri için repository'nin davranışsal taklidi.</summary>
internal sealed class InMemoryExchangeRateRepository : IExchangeRateRepository
{
    public List<ExchangeRateResponse> SavedSnapshots { get; } = [];

    public List<(string BankCode, DateTimeOffset FetchedAt, DateTimeOffset? BankUpdateDate, string Error)> Failures { get; } = [];

    public Dictionary<string, DateTimeOffset> LastSuccessful { get; } = [];

    /// <summary>Ayarlanırsa SaveRatesAsync bu istisnayı fırlatır (hiçbir şey kaydedilmez).</summary>
    public Exception? SaveException { get; set; }

    public Exception? RecordFailureException { get; set; }

    public int SaveCallCount { get; private set; }

    public Task<DateTimeOffset?> GetLastSuccessfulUpdateAsync(string bankCode, CancellationToken cancellationToken) =>
        Task.FromResult(LastSuccessful.TryGetValue(bankCode, out var date) ? date : (DateTimeOffset?)null);

    public Task<int> SaveRatesAsync(ExchangeRateResponse response, CancellationToken cancellationToken)
    {
        SaveCallCount++;
        if (SaveException is not null)
        {
            return Task.FromException<int>(SaveException);
        }

        SavedSnapshots.Add(response);
        LastSuccessful[response.BankCode] = response.BankUpdateDate;
        return Task.FromResult(response.Rates.Count);
    }

    public Task RecordFailedSyncAsync(string bankCode, DateTimeOffset fetchedAt, DateTimeOffset? bankUpdateDate, string errorMessage, CancellationToken cancellationToken)
    {
        if (RecordFailureException is not null)
        {
            return Task.FromException(RecordFailureException);
        }

        Failures.Add((bankCode, fetchedAt, bankUpdateDate, errorMessage));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CurrencyRateSnapshot>> GetLatestRatesAsync(string bankCode, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<CurrencyRateSnapshot>> GetRateHistoryAsync(string bankCode, string currencyCode, DateTimeOffset? fromDate, DateTimeOffset? toDate, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
