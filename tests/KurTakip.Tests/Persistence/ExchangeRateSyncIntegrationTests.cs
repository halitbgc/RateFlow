using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Core.Services;
using KurTakip.Infrastructure.Persistence;
using KurTakip.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Persistence;

/// <summary>Sync servisi + gerçek repository + SQL Server: spesifikasyondaki iş kurallarının uçtan uca doğrulaması.</summary>
public sealed class ExchangeRateSyncIntegrationTests(SqlServerTestDatabase database) : IClassFixture<SqlServerTestDatabase>, IAsyncLifetime
{
    private static readonly DateTimeOffset Update0937 = TestData.BankTime(9, 37, 40);
    private static readonly DateTimeOffset Update0939 = TestData.BankTime(9, 39, 15);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 6, 40, 0, TimeSpan.Zero));

    public Task InitializeAsync() => SqlServerTestDatabase.IsAvailable ? database.ResetAsync() : Task.CompletedTask;

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<SyncResult> SyncAsync(FakeExchangeRateProvider provider)
    {
        await using var db = database.CreateContext();
        var repository = new ExchangeRateRepository(db, _time, NullLogger<ExchangeRateRepository>.Instance);
        var service = new ExchangeRateSyncService([provider], repository, FakePriceAlertService.None, _time, NullLogger<ExchangeRateSyncService>.Instance);
        return Assert.Single(await service.SyncAllAsync(CancellationToken.None));
    }

    private async Task<(int Rates, int Successes, int Failures)> CountsAsync()
    {
        await using var db = database.CreateContext();
        return (
            await db.CurrencyRates.CountAsync(),
            await db.BankSyncHistories.CountAsync(h => h.Status == Core.Entities.SyncStatus.Success),
            await db.BankSyncHistories.CountAsync(h => h.Status == Core.Entities.SyncStatus.Failed));
    }

    [SqlServerFact]
    public async Task SameUpdateDate_SecondSyncCreatesNoRecords()
    {
        await SyncAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        var result = await SyncAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        Assert.Equal(SyncOutcome.NoChange, result.Outcome);
        Assert.Equal((3, 1, 0), await CountsAsync());
    }

    [SqlServerFact]
    public async Task DifferentUpdateDate_CreatesNewSnapshot()
    {
        await SyncAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        var result = await SyncAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        Assert.Equal((6, 2, 0), await CountsAsync());
    }

    [SqlServerFact]
    public async Task HttpError_LeavesRatesAndLastSuccessfulDateUnchanged()
    {
        await SyncAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        await SyncAsync(FakeExchangeRateProvider.Throwing(TestData.BankCode, new ExchangeRateFetchException("HTTP 503")));

        Assert.Equal((3, 1, 1), await CountsAsync());
        await AssertLastSuccessfulAsync(Update0937);
    }

    [SqlServerFact]
    public async Task ParseError_LeavesRatesAndLastSuccessfulDateUnchanged()
    {
        await SyncAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        await SyncAsync(FakeExchangeRateProvider.Throwing(TestData.BankCode, new ExchangeRateParseException("Tablo yok")));

        Assert.Equal((3, 1, 1), await CountsAsync());
        await AssertLastSuccessfulAsync(Update0937);
    }

    [SqlServerFact]
    public async Task InvalidData_CreatesNoPartialRecords()
    {
        var response = TestData.Response(
            Update0937,
            new ExchangeRateItem("USD", "Amerikan doları", 50m, 51m, 0m),
            new ExchangeRateItem("EUR", "Euro", -55m, 56m, 0m));

        var result = await SyncAsync(FakeExchangeRateProvider.Returning(response));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal((0, 0, 1), await CountsAsync());
    }

    private async Task AssertLastSuccessfulAsync(DateTimeOffset expected)
    {
        await using var db = database.CreateContext();
        var repository = new ExchangeRateRepository(db, _time, NullLogger<ExchangeRateRepository>.Instance);
        Assert.Equal(expected, await repository.GetLastSuccessfulUpdateAsync(TestData.BankCode, CancellationToken.None));
    }
}
