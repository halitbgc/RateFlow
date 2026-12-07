using KurTakip.Core.Abstractions;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Core.Services;
using KurTakip.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Services;

public class ExchangeRateSyncServiceTests
{
    private static readonly DateTimeOffset Update0937 = TestData.BankTime(9, 37, 40);
    private static readonly DateTimeOffset Update0939 = TestData.BankTime(9, 39, 15);

    private readonly InMemoryExchangeRateRepository _repository = new();
    private readonly FakePriceAlertService _alerts = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 6, 40, 0, TimeSpan.Zero));

    private ExchangeRateSyncService CreateService(params IExchangeRateProvider[] providers) =>
        new(providers, _repository, _alerts, _time, NullLogger<ExchangeRateSyncService>.Instance);

    private async Task<SyncResult> SyncOnceAsync(IExchangeRateProvider provider) =>
        Assert.Single(await CreateService(provider).SyncAllAsync(CancellationToken.None));

    [Fact]
    public async Task FirstSync_NoPreviousSuccess_SavesSnapshot()
    {
        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        Assert.Equal(3, result.SavedCount);
        Assert.Equal(Update0937, Assert.Single(_repository.SavedSnapshots).BankUpdateDate);
        Assert.Empty(_repository.Failures);
    }

    [Fact]
    public async Task SameUpdateDate_DoesNotSaveAnything()
    {
        _repository.LastSuccessful[TestData.BankCode] = Update0937;

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        Assert.Equal(SyncOutcome.NoChange, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
        Assert.Empty(_repository.Failures);
    }

    [Fact]
    public async Task SameInstantWithDifferentOffset_IsTreatedAsSameUpdate()
    {
        // 09:37:40 +03:00 == 06:37:40 UTC: string değil, an karşılaştırılır.
        _repository.LastSuccessful[TestData.BankCode] = Update0937.ToUniversalTime();

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        Assert.Equal(SyncOutcome.NoChange, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
    }

    [Fact]
    public async Task DifferentUpdateDate_SavesNewSnapshot()
    {
        _repository.LastSuccessful[TestData.BankCode] = Update0937;

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        Assert.Equal(Update0939, Assert.Single(_repository.SavedSnapshots).BankUpdateDate);
    }

    [Fact]
    public async Task Scenario_FromSpecification_SavesOnlyWhenBankDateChanges()
    {
        var current = TestData.Response(Update0937);
        var provider = new FakeExchangeRateProvider(TestData.BankCode, _ => Task.FromResult(current));
        var service = CreateService(provider);

        await service.SyncAllAsync(CancellationToken.None);   // 09:37:40 → kaydedilir
        await service.SyncAllAsync(CancellationToken.None);   // hâlâ 09:37:40 → kayıt yok
        current = TestData.Response(Update0939);
        await service.SyncAllAsync(CancellationToken.None);   // 09:39:15 → yeni snapshot

        Assert.Equal([Update0937, Update0939], _repository.SavedSnapshots.Select(s => s.BankUpdateDate));
    }

    [Fact]
    public async Task OlderUpdateDate_IsIgnored()
    {
        _repository.LastSuccessful[TestData.BankCode] = Update0939;

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0937)));

        Assert.Equal(SyncOutcome.NoChange, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
    }

    [Fact]
    public async Task HttpError_RecordsFailureAndKeepsLastSuccessfulDate()
    {
        _repository.LastSuccessful[TestData.BankCode] = Update0937;

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Throwing(TestData.BankCode, new ExchangeRateFetchException("HTTP 503")));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
        Assert.Equal(Update0937, _repository.LastSuccessful[TestData.BankCode]);
        var failure = Assert.Single(_repository.Failures);
        Assert.Null(failure.BankUpdateDate);
        Assert.Equal(_time.GetUtcNow(), failure.FetchedAt);
        Assert.Contains("HTTP 503", failure.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ParseError_RecordsFailureAndDoesNotSave()
    {
        var result = await SyncOnceAsync(FakeExchangeRateProvider.Throwing(TestData.BankCode, new ExchangeRateParseException("Kur tablosu bulunamadı")));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
        Assert.Empty(_repository.LastSuccessful);
        Assert.Single(_repository.Failures);
    }

    [Fact]
    public async Task InvalidData_RecordsFailureWithBankDateAndDoesNotSave()
    {
        var response = TestData.Response(
            Update0939,
            new ExchangeRateItem("USD", "Amerikan doları", 50m, 51m, 0.1m),
            new ExchangeRateItem("EUR", "Euro", -1m, 55m, 0.1m));

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(response));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
        var failure = Assert.Single(_repository.Failures);
        Assert.Equal(Update0939, failure.BankUpdateDate);
        Assert.Contains("ExchangeRateValidationException", failure.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DuplicateCurrencyInSnapshot_DoesNotSave()
    {
        var usd = new ExchangeRateItem("USD", "Amerikan doları", 50m, 51m, 0.1m);

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939, usd, usd)));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(0, _repository.SaveCallCount);
    }

    [Fact]
    public async Task DatabaseError_RecordsFailureAndKeepsLastSuccessfulDate()
    {
        _repository.LastSuccessful[TestData.BankCode] = Update0937;
        _repository.SaveException = new ExchangeRatePersistenceException("Bağlantı koptu");

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Equal(Update0937, _repository.LastSuccessful[TestData.BankCode]);
        Assert.Equal(Update0939, Assert.Single(_repository.Failures).BankUpdateDate);
    }

    [Fact]
    public async Task FailedSync_IsRetriedOnNextRun()
    {
        _repository.SaveException = new ExchangeRatePersistenceException("Geçici hata");
        var service = CreateService(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        await service.SyncAllAsync(CancellationToken.None);
        _repository.SaveException = null;
        var result = Assert.Single(await service.SyncAllAsync(CancellationToken.None));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        Assert.Single(_repository.SavedSnapshots);
    }

    [Fact]
    public async Task DuplicateSnapshotSavedByAnotherProcess_IsNotAFailure()
    {
        _repository.SaveException = new ExchangeRatePersistenceException("Unique index") { IsDuplicateSnapshot = true };

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        Assert.Equal(SyncOutcome.NoChange, result.Outcome);
        Assert.Empty(_repository.Failures);
    }

    [Fact]
    public async Task UnexpectedError_IsRecordedAndNotThrown()
    {
        var result = await SyncOnceAsync(FakeExchangeRateProvider.Throwing(TestData.BankCode, new InvalidOperationException("Beklenmeyen")));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
        Assert.Single(_repository.Failures);
    }

    [Fact]
    public async Task FailureRecordingError_IsSwallowed()
    {
        _repository.RecordFailureException = new InvalidOperationException("DB kapalı");

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Throwing(TestData.BankCode, new ExchangeRateFetchException("timeout")));

        Assert.Equal(SyncOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Cancellation_IsPropagatedAndNotRecordedAsFailure()
    {
        using var cts = new CancellationTokenSource();
        var provider = new FakeExchangeRateProvider(TestData.BankCode, ct =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(TestData.Response(Update0939));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService(provider).SyncAllAsync(cts.Token));

        Assert.Empty(_repository.Failures);
        Assert.Equal(0, _repository.SaveCallCount);
    }

    [Fact]
    public async Task OneBankFailing_DoesNotAffectOtherBanks()
    {
        var failing = FakeExchangeRateProvider.Throwing("OTHER_BANK", new ExchangeRateFetchException("down"));
        var working = FakeExchangeRateProvider.Returning(TestData.Response(Update0939));

        var results = await CreateService(failing, working).SyncAllAsync(CancellationToken.None);

        Assert.Equal([SyncOutcome.Failed, SyncOutcome.Success], results.Select(r => r.Outcome));
        Assert.Equal("OTHER_BANK", Assert.Single(_repository.Failures).BankCode);
        Assert.Single(_repository.SavedSnapshots);
    }

    [Fact]
    public async Task PriceAlerts_AreEvaluatedOnlyForNewlySavedSnapshots()
    {
        var current = TestData.Response(Update0937);
        var service = CreateService(new FakeExchangeRateProvider(TestData.BankCode, _ => Task.FromResult(current)));

        await service.SyncAllAsync(CancellationToken.None);   // yeni → değerlendirilir
        await service.SyncAllAsync(CancellationToken.None);   // değişiklik yok → değerlendirilmez
        _repository.SaveException = new ExchangeRatePersistenceException("DB");
        current = TestData.Response(Update0939);
        await service.SyncAllAsync(CancellationToken.None);   // kayıt başarısız → değerlendirilmez

        Assert.Equal(Update0937, Assert.Single(_alerts.Evaluated).BankUpdateDate);
    }

    [Fact]
    public async Task PriceAlertFailure_DoesNotAffectSyncResult()
    {
        _alerts.Exception = new InvalidOperationException("Alarm hatası");

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
        Assert.Empty(_repository.Failures);
    }

    [Fact]
    public async Task LastUpdateDates_AreTrackedPerBank()
    {
        _repository.LastSuccessful["OTHER_BANK"] = Update0939;

        var result = await SyncOnceAsync(FakeExchangeRateProvider.Returning(TestData.Response(Update0939)));

        Assert.Equal(SyncOutcome.Success, result.Outcome);
    }
}
