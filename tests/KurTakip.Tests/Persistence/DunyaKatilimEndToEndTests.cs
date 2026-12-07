using System.Net;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;
using KurTakip.Core.Services;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using KurTakip.Infrastructure.Persistence;
using KurTakip.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Persistence;

/// <summary>
/// Uçtan uca zincir: sahte HTTP yanıtı → gerçek provider → gerçek HTML parser → sync servisi → gerçek repository → SQL Server.
/// Gerçek banka sitesine bağlanılmaz; yanıtlar fixture dosyalarından gelir.
/// </summary>
public sealed class DunyaKatilimEndToEndTests(SqlServerTestDatabase database) : IClassFixture<SqlServerTestDatabase>, IAsyncLifetime
{
    private const string LiveFixture = "currencies-2026-12-07.html";
    private static readonly DateTimeOffset LiveFixtureDate = new(2026, 12, 7, 11, 3, 31, TimeSpan.FromHours(3));

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 8, 5, 0, TimeSpan.Zero));
    private readonly DunyaKatilimOptions _options = new()
    {
        BankCode = TestData.BankCode,
        BankUrl = "https://example.test/RemoteWidget/currencies-subpage",
    };

    public Task InitializeAsync() => SqlServerTestDatabase.IsAvailable ? database.ResetAsync() : Task.CompletedTask;

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<SyncResult> SyncAsync(HttpStatusCode statusCode, string html)
    {
        using var httpClient = new HttpClient(StubHttpMessageHandler.Returning(statusCode, html));
        var options = Options.Create(_options);
        var provider = new DunyaKatilimRateProvider(
            httpClient,
            new DunyaKatilimHtmlParser(options),
            options,
            _time,
            NullLogger<DunyaKatilimRateProvider>.Instance);

        await using var db = database.CreateContext();
        var repository = new ExchangeRateRepository(db, _time, NullLogger<ExchangeRateRepository>.Instance);
        var service = new ExchangeRateSyncService([provider], repository, FakePriceAlertService.None, _time, NullLogger<ExchangeRateSyncService>.Instance);
        return Assert.Single(await service.SyncAllAsync(CancellationToken.None));
    }

    private async Task<DbState> ReadStateAsync()
    {
        await using var db = database.CreateContext();
        return new DbState(
            await db.CurrencyRates.CountAsync(),
            await db.Currencies.CountAsync(),
            await db.BankSyncHistories.Where(h => h.Status == SyncStatus.Success).MaxAsync(h => h.LastUpdateDate),
            await db.BankSyncHistories.CountAsync(h => h.Status == SyncStatus.Failed));
    }

    private sealed record DbState(int Rates, int Currencies, DateTimeOffset? LastSuccessfulUpdate, int Failures);

    [SqlServerFact]
    public async Task LiveHtml_IsFetchedParsedAndStored()
    {
        var result = await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(LiveFixture));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        Assert.Equal(14, result.ParsedCount);
        Assert.Equal(5, result.SavedCount);
        Assert.Equal(new DbState(5, 14, LiveFixtureDate, 0), await ReadStateAsync());

        await using var db = database.CreateContext();
        var gbp = await db.CurrencyRates.Include(r => r.Currency).SingleAsync(r => r.Currency.Code == "GBP");
        Assert.Equal("İngiliz sterlini", gbp.Currency.Name);
        Assert.Equal(66.0603m, gbp.BankBuy);
        Assert.Equal(66.4076m, gbp.BankSell);
    }

    [SqlServerFact]
    public async Task SameHtmlFetchedAgain_CreatesNoNewRecords()
    {
        await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(LiveFixture));
        var before = await ReadStateAsync();

        var result = await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(LiveFixture));

        Assert.Equal(SyncOutcome.NoChange, result.Outcome);
        Assert.Equal(before, await ReadStateAsync());
    }

    [SqlServerFact]
    public async Task ChangedUpdateDate_CreatesSecondSnapshotAndKeepsFirst()
    {
        await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(LiveFixture));
        var updatedHtml = Fixture.DunyaKatilim(LiveFixture)
            .Replace("7.12.2026 11:03:31", "7.12.2026 11:04:15", StringComparison.Ordinal)
            .Replace("50.9266", "50.9300", StringComparison.Ordinal);

        var result = await SyncAsync(HttpStatusCode.OK, updatedHtml);

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        await using var db = database.CreateContext();
        var usd = await db.CurrencyRates.Where(r => r.Currency.Code == "USD").OrderBy(r => r.BankUpdateDate).Select(r => r.BankBuy).ToListAsync();
        Assert.Equal([50.9266m, 50.9300m], usd);
    }

    [SqlServerFact]
    public async Task HttpServerError_LeavesDatabaseUnchangedExceptFailureLog()
    {
        await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(LiveFixture));
        var before = await ReadStateAsync();

        var result = await SyncAsync(HttpStatusCode.ServiceUnavailable, "Service Unavailable");

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(before with { Failures = 1 }, await ReadStateAsync());
    }

    [SqlServerTheory]
    [InlineData("missing-table.html")]
    [InlineData("missing-cell.html")]
    [InlineData("invalid-number.html")]
    public async Task BrokenHtml_LeavesDatabaseUnchangedExceptFailureLog(string fixture)
    {
        await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(LiveFixture));
        var before = await ReadStateAsync();

        var result = await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim(fixture));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(before with { Failures = 1 }, await ReadStateAsync());
    }

    [SqlServerFact]
    public async Task NewCurrencyFromBank_IsAddedAutomaticallyAsInactive()
    {
        var result = await SyncAsync(HttpStatusCode.OK, Fixture.DunyaKatilim("new-currency.html"));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        await using var db = database.CreateContext();
        var qar = await db.Currencies.SingleAsync(c => c.Code == "QAR");
        Assert.Equal("Katar riyali", qar.Name);
        Assert.False(qar.IsActive);
        Assert.False(await db.CurrencyRates.AnyAsync(r => r.CurrencyId == qar.Id));
    }
}
