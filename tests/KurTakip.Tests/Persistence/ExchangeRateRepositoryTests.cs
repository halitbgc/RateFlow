using KurTakip.Core.Entities;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using KurTakip.Infrastructure.Persistence;
using KurTakip.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Persistence;

/// <summary>Repository'nin gerçek SQL Server üzerindeki davranışı (transaction, indeksler, datetimeoffset).</summary>
public sealed class ExchangeRateRepositoryTests(SqlServerTestDatabase database) : IClassFixture<SqlServerTestDatabase>, IAsyncLifetime
{
    private const string Bank = TestData.BankCode;
    private static readonly DateTimeOffset Update0937 = TestData.BankTime(9, 37, 40);
    private static readonly DateTimeOffset Update0939 = TestData.BankTime(9, 39, 15);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 6, 40, 0, TimeSpan.Zero));

    public Task InitializeAsync() => SqlServerTestDatabase.IsAvailable ? database.ResetAsync() : Task.CompletedTask;

    public Task DisposeAsync() => Task.CompletedTask;

    private ExchangeRateRepository CreateRepository(ExchangeRateDbContext db) =>
        new(db, _time, NullLogger<ExchangeRateRepository>.Instance);

    private async Task<int> SaveAsync(ExchangeRateResponse response, params IInterceptor[] interceptors)
    {
        await using var db = database.CreateContext(interceptors);
        return await CreateRepository(db).SaveRatesAsync(response, CancellationToken.None);
    }

    private static ExchangeRateResponse LiveResponse(DateTimeOffset? updateDate = null)
    {
        var parser = new DunyaKatilimHtmlParser(Options.Create(new DunyaKatilimOptions()));
        var parsed = parser.Parse(Fixture.DunyaKatilim("currencies-2026-12-07.html"));
        return parsed with { BankCode = Bank, BankUpdateDate = updateDate ?? parsed.BankUpdateDate, FetchedAt = parsed.BankUpdateDate.AddSeconds(3) };
    }

    [SqlServerFact]
    public async Task SaveRates_LiveSnapshot_StoresOnlyActiveCurrenciesInOneSnapshot()
    {
        var response = LiveResponse();

        var saved = await SaveAsync(response);

        Assert.Equal(5, saved);
        await using var db = database.CreateContext();
        var rates = await db.CurrencyRates.Include(r => r.Currency).ToListAsync();
        Assert.Equal(["EUR", "GBP", "USD", "XAG", "XAU"], rates.Select(r => r.Currency.Code).Order());
        Assert.All(rates, r => Assert.Equal(response.BankUpdateDate, r.BankUpdateDate));
        Assert.All(rates, r => Assert.Equal(Bank, r.BankCode));

        var usd = rates.Single(r => r.Currency.Code == "USD");
        Assert.Equal(50.9266m, usd.BankBuy);
        Assert.Equal(51.0204m, usd.BankSell);
        Assert.Equal(0.21m, usd.ChangeRate);
        Assert.Equal(6141.3765m, rates.Single(r => r.Currency.Code == "XAU").BankBuy);

        var history = Assert.Single(await db.BankSyncHistories.ToListAsync());
        Assert.Equal(SyncStatus.Success, history.Status);
        Assert.Equal(5, history.CurrencyCount);
        Assert.Equal(response.BankUpdateDate, history.LastUpdateDate);
        Assert.Null(history.ErrorMessage);
    }

    [SqlServerFact]
    public async Task SaveRates_BankDate_RoundTripsWithTurkeyOffset()
    {
        await SaveAsync(TestData.Response(Update0937));

        await using var db = database.CreateContext();
        var stored = await db.CurrencyRates.Select(r => r.BankUpdateDate).FirstAsync();
        Assert.Equal(TimeSpan.FromHours(3), stored.Offset);
        Assert.Equal(new DateTime(2026, 12, 7, 9, 37, 40), stored.DateTime);
    }

    [SqlServerFact]
    public async Task SaveRates_NewCurrencies_AreAddedAsInactiveWithoutRates()
    {
        await SaveAsync(LiveResponse());

        await using var db = database.CreateContext();
        var currencies = await db.Currencies.AsNoTracking().ToDictionaryAsync(c => c.Code);
        Assert.Equal(14, currencies.Count);
        Assert.False(currencies["CHF"].IsActive);
        Assert.Equal("İsviçre frangı", currencies["CHF"].Name);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, currencies["CHF"].CreatedAt);
        Assert.False(await db.CurrencyRates.AnyAsync(r => r.Currency.Code == "CHF"));
    }

    [SqlServerFact]
    public async Task SaveRates_ActivatedCurrency_IsStoredInNextSnapshot()
    {
        var qar = new ExchangeRateItem("QAR", "Katar riyali", 13.9m, 14.2m, -0.05m);
        await SaveAsync(TestData.Response(Update0937, qar));
        await using (var db = database.CreateContext())
        {
            await db.Currencies.Where(c => c.Code == "QAR").ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, true));
        }

        var saved = await SaveAsync(TestData.Response(Update0939, qar));

        Assert.Equal(1, saved);
    }

    [SqlServerFact]
    public async Task SaveRates_ChangedCurrencyName_IsUpdated()
    {
        await SaveAsync(TestData.Response(Update0937, new ExchangeRateItem("USD", "ABD doları", 50m, 51m, 0m)));

        await using var db = database.CreateContext();
        Assert.Equal("ABD doları", await db.Currencies.Where(c => c.Code == "USD").Select(c => c.Name).SingleAsync());
    }

    [SqlServerFact]
    public async Task SaveRates_SameSnapshotTwice_IsRejectedAndNothingIsAdded()
    {
        await SaveAsync(TestData.Response(Update0937));

        var ex = await Assert.ThrowsAsync<ExchangeRatePersistenceException>(() => SaveAsync(TestData.Response(Update0937)));

        Assert.True(ex.IsDuplicateSnapshot);
        await using var db = database.CreateContext();
        Assert.Equal(3, await db.CurrencyRates.CountAsync());
        Assert.Equal(1, await db.BankSyncHistories.CountAsync());
    }

    [SqlServerFact]
    public async Task SaveRates_DatabaseError_RollsBackEverything()
    {
        var response = TestData.Response(Update0937, new ExchangeRateItem("USD", "Amerikan doları", 50m, 51m, 0m), new ExchangeRateItem("QAR", "Katar riyali", 13.9m, 14.2m, 0m));

        var ex = await Assert.ThrowsAsync<ExchangeRatePersistenceException>(() => SaveAsync(response, new FailingSaveChangesInterceptor()));

        Assert.False(ex.IsDuplicateSnapshot);
        await using var db = database.CreateContext();
        Assert.Equal(0, await db.CurrencyRates.CountAsync());
        Assert.Equal(0, await db.BankSyncHistories.CountAsync());
        Assert.False(await db.Currencies.AnyAsync(c => c.Code == "QAR"));
    }

    [SqlServerFact]
    public async Task SaveRates_OldSnapshotsArePreservedUnchanged()
    {
        await SaveAsync(TestData.Response(Update0937, new ExchangeRateItem("USD", "Amerikan doları", 50m, 51m, 0.1m)));
        await SaveAsync(TestData.Response(Update0939, new ExchangeRateItem("USD", "Amerikan doları", 52m, 53m, 0.2m)));

        await using var db = database.CreateContext();
        var history = await CreateRepository(db).GetRateHistoryAsync(Bank, "USD", null, null, CancellationToken.None);
        Assert.Equal([Update0939, Update0937], history.Select(h => h.BankUpdateDate));
        Assert.Equal([52m, 50m], history.Select(h => h.BankBuy));
    }

    [SqlServerFact]
    public async Task GetLastSuccessfulUpdate_IgnoresFailuresAndOtherBanks()
    {
        await SaveAsync(TestData.Response(Update0937));
        await SaveAsync(TestData.Response(Update0939.AddHours(1)) with { BankCode = "OTHER_BANK" });
        await using var db = database.CreateContext();
        var repository = CreateRepository(db);
        await repository.RecordFailedSyncAsync(Bank, _time.GetUtcNow(), Update0939, "Hata", CancellationToken.None);

        Assert.Equal(Update0937, await repository.GetLastSuccessfulUpdateAsync(Bank, CancellationToken.None));
        Assert.Null(await repository.GetLastSuccessfulUpdateAsync("UNKNOWN", CancellationToken.None));
    }

    [SqlServerFact]
    public async Task RecordFailedSync_AfterFailedSave_DoesNotPersistLeftoverEntitiesAndTruncatesMessage()
    {
        await using var db = database.CreateContext();
        var failingDb = database.CreateContext(new FailingSaveChangesInterceptor());
        await using (failingDb)
        {
            var repository = CreateRepository(failingDb);
            await Assert.ThrowsAsync<ExchangeRatePersistenceException>(() => repository.SaveRatesAsync(TestData.Response(Update0937), CancellationToken.None));
        }

        await CreateRepository(db).RecordFailedSyncAsync(Bank, _time.GetUtcNow(), null, new string('x', 2500), CancellationToken.None);

        Assert.Equal(0, await db.CurrencyRates.CountAsync());
        var failure = Assert.Single(await db.BankSyncHistories.AsNoTracking().ToListAsync());
        Assert.Equal(SyncStatus.Failed, failure.Status);
        Assert.Null(failure.LastUpdateDate);
        Assert.Equal(2000, failure.ErrorMessage!.Length);
    }

    [SqlServerFact]
    public async Task GetLatestRates_ReturnsOnlyMostRecentSnapshot()
    {
        await SaveAsync(TestData.Response(Update0937));
        await SaveAsync(TestData.Response(Update0939, new ExchangeRateItem("USD", "Amerikan doları", 52m, 53m, 0.2m)));

        await using var db = database.CreateContext();
        var latest = await CreateRepository(db).GetLatestRatesAsync(Bank, CancellationToken.None);

        var usd = Assert.Single(latest);
        Assert.Equal("USD", usd.CurrencyCode);
        Assert.Equal(Update0939, usd.BankUpdateDate);
    }

    [SqlServerFact]
    public async Task GetRateHistory_FiltersByDateRange()
    {
        await SaveAsync(TestData.Response(Update0937));
        await SaveAsync(TestData.Response(Update0939));

        await using var db = database.CreateContext();
        var repository = CreateRepository(db);

        var fromOnly = await repository.GetRateHistoryAsync(Bank, "EUR", Update0939, null, CancellationToken.None);
        var toOnly = await repository.GetRateHistoryAsync(Bank, "EUR", null, Update0937, CancellationToken.None);
        var both = await repository.GetRateHistoryAsync(Bank, "EUR", Update0937, Update0939, CancellationToken.None);
        var unknown = await repository.GetRateHistoryAsync(Bank, "XYZ", null, null, CancellationToken.None);

        Assert.Equal(Update0939, Assert.Single(fromOnly).BankUpdateDate);
        Assert.Equal(Update0937, Assert.Single(toOnly).BankUpdateDate);
        Assert.Equal(2, both.Count);
        Assert.Empty(unknown);
    }
}
