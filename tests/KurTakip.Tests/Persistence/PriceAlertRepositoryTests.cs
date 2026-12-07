using KurTakip.Core.Alerts;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;
using KurTakip.Infrastructure.Persistence;
using KurTakip.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Persistence;

public sealed class PriceAlertRepositoryTests(SqlServerTestDatabase database) : IClassFixture<SqlServerTestDatabase>, IAsyncLifetime
{
    private static readonly TimeSpan Tr = TimeSpan.FromHours(3);
    private static readonly DateTimeOffset TodayStart = new(2026, 12, 7, 0, 0, 0, Tr);

    public async Task InitializeAsync()
    {
        if (!SqlServerTestDatabase.IsAvailable)
        {
            return;
        }

        await database.ResetAsync();
        await using var db = database.CreateContext();
        await db.PriceAlertNotifications.ExecuteDeleteAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task SaveSnapshotAsync(DateTimeOffset at, decimal xauSell)
    {
        await using var db = database.CreateContext();
        var repository = new ExchangeRateRepository(db, new FakeTimeProvider(at), NullLogger<ExchangeRateRepository>.Instance);
        await repository.SaveRatesAsync(TestData.Response(at, new ExchangeRateItem("XAU", "Altın", xauSell - 40m, xauSell, 0m)), CancellationToken.None);
    }

    private static PriceAlert Alert(AlertDirection direction) => new(
        TestData.BankCode, "XAU", "Altın", direction, new DateOnly(2026, 12, 7), 2m, AlertPriceType.Sell,
        6100m, TodayStart.AddSeconds(-10), 6300m, TodayStart.AddHours(9), 3.2787m, 6260m, 6300m);

    [SqlServerFact]
    public async Task GetLastRateBefore_ReturnsLastRecordOfPreviousDay()
    {
        await SaveSnapshotAsync(TodayStart.AddHours(-5), 6050m);
        await SaveSnapshotAsync(TodayStart.AddSeconds(-10), 6100m);
        await SaveSnapshotAsync(TodayStart, 6110m);
        await SaveSnapshotAsync(TodayStart.AddHours(9), 6300m);

        await using var db = database.CreateContext();
        var reference = await new PriceAlertRepository(db).GetLastRateBeforeAsync(TestData.BankCode, "XAU", TodayStart, CancellationToken.None);

        Assert.NotNull(reference);
        Assert.Equal(6100m, reference.BankSell);
        Assert.Equal(TodayStart.AddSeconds(-10), reference.BankUpdateDate);
    }

    [SqlServerFact]
    public async Task GetLastRateBefore_NoPreviousRecord_ReturnsNull()
    {
        await SaveSnapshotAsync(TodayStart.AddHours(9), 6300m);

        await using var db = database.CreateContext();
        Assert.Null(await new PriceAlertRepository(db).GetLastRateBeforeAsync(TestData.BankCode, "XAU", TodayStart, CancellationToken.None));
    }

    [SqlServerFact]
    public async Task RecordAlert_IsUniquePerBankCurrencyDirectionAndDay()
    {
        await using var db = database.CreateContext();
        var repository = new PriceAlertRepository(db);
        var sentAt = TodayStart.AddHours(9);

        Assert.False(await repository.IsAlertSentAsync(TestData.BankCode, "XAU", AlertDirection.Up, new DateOnly(2026, 12, 7), CancellationToken.None));
        Assert.True(await repository.RecordAlertAsync(Alert(AlertDirection.Up), sentAt, CancellationToken.None));
        Assert.False(await repository.RecordAlertAsync(Alert(AlertDirection.Up), sentAt, CancellationToken.None));
        Assert.True(await repository.RecordAlertAsync(Alert(AlertDirection.Down), sentAt, CancellationToken.None));

        Assert.True(await repository.IsAlertSentAsync(TestData.BankCode, "XAU", AlertDirection.Up, new DateOnly(2026, 12, 7), CancellationToken.None));
        Assert.False(await repository.IsAlertSentAsync(TestData.BankCode, "XAU", AlertDirection.Up, new DateOnly(2026, 12, 8), CancellationToken.None));
        var stored = await db.PriceAlertNotifications.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.Equal(3.2787m, stored[0].ChangePercent);
        Assert.Equal(Tr, stored[0].PriceDate.Offset);
    }
}
