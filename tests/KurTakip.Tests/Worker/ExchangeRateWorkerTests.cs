using KurTakip.Core.Abstractions;
using KurTakip.Core.Models;
using KurTakip.Infrastructure.Configuration;
using KurTakip.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Worker;

public sealed class ExchangeRateWorkerTests : IAsyncDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 6, 40, 0, TimeSpan.Zero));
    private readonly FakeSyncService _sync = new();
    private readonly ExchangeRateSettings _settings = new() { PollingIntervalSeconds = 10 };
    private readonly ServiceProvider _services;
    private ExchangeRateWorker? _worker;

    public ExchangeRateWorkerTests()
    {
        _services = new ServiceCollection()
            .AddScoped<IExchangeRateSyncService>(_ => _sync)
            .BuildServiceProvider();
    }

    private async Task<ExchangeRateWorker> StartAsync()
    {
        var monitor = new StaticOptionsMonitor(_settings);
        _worker = new ExchangeRateWorker(_services.GetRequiredService<IServiceScopeFactory>(), monitor, _time, NullLogger<ExchangeRateWorker>.Instance);
        await _worker.StartAsync(CancellationToken.None);
        return _worker;
    }

    /// <summary>Sanal zamanı adım adım ilerletir; koşul sağlanınca durur.</summary>
    private async Task AdvanceUntilAsync(Func<bool> condition, TimeSpan max)
    {
        for (var elapsed = TimeSpan.Zero; elapsed <= max && !condition(); elapsed += TimeSpan.FromSeconds(1))
        {
            await Task.Delay(10);
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        await WaitUntilAsync(condition);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task FirstSync_RunsImmediatelyOnStart()
    {
        await StartAsync();

        await WaitUntilAsync(() => _sync.CallCount == 1);

        Assert.Equal(1, _sync.CallCount);
    }

    [Fact]
    public async Task Sync_RepeatsEveryPollingInterval()
    {
        await StartAsync();
        await WaitUntilAsync(() => _sync.CallCount == 1);

        await Task.Delay(50);
        _time.Advance(TimeSpan.FromSeconds(9));
        await Task.Delay(50);
        Assert.Equal(1, _sync.CallCount);

        await AdvanceUntilAsync(() => _sync.CallCount == 3, TimeSpan.FromSeconds(30));
        Assert.Equal(3, _sync.CallCount);
    }

    [Fact]
    public async Task FailedRun_DoesNotStopWorker()
    {
        _sync.ThrowOnCall = 1;
        await StartAsync();

        await AdvanceUntilAsync(() => _sync.CallCount == 2, TimeSpan.FromSeconds(30));

        Assert.Equal(2, _sync.CallCount);
        Assert.False(_worker!.ExecuteTask!.IsFaulted);
    }

    [Fact]
    public async Task Disabled_DoesNotSync()
    {
        _settings.Enabled = false;
        await StartAsync();

        await AdvanceUntilAsync(() => false, TimeSpan.FromSeconds(30));

        Assert.Equal(0, _sync.CallCount);
    }

    [Fact]
    public async Task LongRunningSync_IsNeverRunConcurrently()
    {
        _sync.Gate = new TaskCompletionSource();
        await StartAsync();
        await WaitUntilAsync(() => _sync.CallCount == 1);

        await AdvanceUntilAsync(() => false, TimeSpan.FromSeconds(60));
        Assert.Equal(1, _sync.CallCount);

        _sync.Gate.SetResult();
        await WaitUntilAsync(() => _sync.CallCount == 2);

        Assert.Equal(1, _sync.MaxConcurrency);
    }

    [Fact]
    public async Task Stop_CancelsInFlightSyncAndCompletesGracefully()
    {
        _sync.Gate = new TaskCompletionSource();
        var worker = await StartAsync();
        await WaitUntilAsync(() => _sync.CallCount == 1);

        await worker.StopAsync(CancellationToken.None);

        Assert.True(_sync.ObservedCancellation);
        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);
    }

    public async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
        }

        await _services.DisposeAsync();
    }

    private sealed class FakeSyncService : IExchangeRateSyncService
    {
        private int _running;

        public int CallCount;

        public int MaxConcurrency;

        public int ThrowOnCall { get; set; }

        public TaskCompletionSource? Gate { get; set; }

        public bool ObservedCancellation { get; private set; }

        public async Task<IReadOnlyList<SyncResult>> SyncAllAsync(CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref CallCount);
            var running = Interlocked.Increment(ref _running);
            MaxConcurrency = Math.Max(MaxConcurrency, running);
            try
            {
                if (call == ThrowOnCall)
                {
                    throw new InvalidOperationException("Simüle edilmiş hata");
                }

                if (Gate is { } gate && call == 1)
                {
                    try
                    {
                        await gate.Task.WaitAsync(cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        ObservedCancellation = true;
                        throw;
                    }
                }

                return [];
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }
    }

    private sealed class StaticOptionsMonitor(ExchangeRateSettings value) : IOptionsMonitor<ExchangeRateSettings>
    {
        public ExchangeRateSettings CurrentValue => value;

        public ExchangeRateSettings Get(string? name) => value;

        public IDisposable? OnChange(Action<ExchangeRateSettings, string?> listener) => null;
    }
}
