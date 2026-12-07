using KurTakip.Core.Alerts;
using KurTakip.Core.Entities;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Alerts;

public class PriceAlertServiceTests
{
    private static readonly TimeSpan Tr = TimeSpan.FromHours(3);
    private static readonly DateTimeOffset YesterdayClose = new(2026, 12, 6, 23, 59, 50, Tr);
    private static readonly DateTimeOffset TodayMorning = new(2026, 12, 7, 9, 37, 40, Tr);

    private readonly InMemoryPriceAlertRepository _repository = new()
    {
        Reference = new CurrencyRateSnapshot("XAU", "Altın", TestData.BankCode, 6000m, 6100m, 0m, YesterdayClose, YesterdayClose),
    };

    private readonly FakeNotificationSender _sender = new();
    private readonly PriceAlertSettings _settings = new();

    public PriceAlertServiceTests()
    {
        _settings.Rules.Add(new PriceAlertRule { BankCode = TestData.BankCode, CurrencyCode = "XAU", ThresholdPercent = 2m });
    }

    private PriceAlertService CreateService() =>
        new(_repository, _sender, Options.Create(_settings), new FakeTimeProvider(TodayMorning), NullLogger<PriceAlertService>.Instance);

    /// <summary>Referans satış fiyatı 6100; verilen satış fiyatıyla XAU içeren snapshot.</summary>
    private static ExchangeRateResponse Snapshot(decimal sell, DateTimeOffset? at = null, decimal? buy = null) =>
        TestData.Response(at ?? TodayMorning, new ExchangeRateItem("XAU", "Altın", buy ?? sell - 40m, sell, 0m));

    private Task EvaluateAsync(ExchangeRateResponse snapshot) => CreateService().EvaluateAsync(snapshot, CancellationToken.None);

    [Theory]
    [InlineData("6222", AlertDirection.Up)]        // +%2,00 (eşik dahil)
    [InlineData("6300", AlertDirection.Up)]        // +%3,28
    [InlineData("5978", AlertDirection.Down)]      // -%2,00
    [InlineData("5800", AlertDirection.Down)]      // -%4,92
    public async Task ThresholdReached_SendsAndRecordsAlert(string sell, AlertDirection expected)
    {
        await EvaluateAsync(Snapshot(decimal.Parse(sell, System.Globalization.CultureInfo.InvariantCulture)));

        var alert = Assert.Single(_repository.Recorded);
        Assert.Equal(expected, alert.Direction);
        Assert.Equal(6100m, alert.ReferencePrice);
        Assert.Equal(YesterdayClose, alert.ReferenceDate);
        Assert.Equal(new DateOnly(2026, 12, 7), alert.AlertDate);
        Assert.Single(_sender.Messages);
    }

    [Theory]
    [InlineData("6221")]   // +%1,98
    [InlineData("5979")]   // -%1,98
    [InlineData("6100")]
    public async Task BelowThreshold_DoesNothing(string sell)
    {
        await EvaluateAsync(Snapshot(decimal.Parse(sell, System.Globalization.CultureInfo.InvariantCulture)));

        Assert.Empty(_sender.Messages);
        Assert.Empty(_repository.Recorded);
    }

    [Fact]
    public async Task SameDirectionSameDay_IsSentOnlyOnce()
    {
        await EvaluateAsync(Snapshot(6300m));
        await EvaluateAsync(Snapshot(6400m, TodayMorning.AddMinutes(5)));
        await EvaluateAsync(Snapshot(6350m, TodayMorning.AddHours(5)));

        Assert.Single(_sender.Messages);
    }

    [Fact]
    public async Task BothDirectionsSameDay_AreSentOnceEach()
    {
        await EvaluateAsync(Snapshot(6300m));
        await EvaluateAsync(Snapshot(5900m, TodayMorning.AddHours(2)));
        await EvaluateAsync(Snapshot(5800m, TodayMorning.AddHours(3)));

        Assert.Equal([AlertDirection.Up, AlertDirection.Down], _repository.Recorded.Select(a => a.Direction));
    }

    [Fact]
    public async Task NextDay_AlertCanBeSentAgain()
    {
        await EvaluateAsync(Snapshot(6300m));
        _repository.Reference = _repository.Reference! with { BankUpdateDate = TodayMorning.AddHours(14) };

        await EvaluateAsync(Snapshot(6500m, new DateTimeOffset(2026, 12, 8, 10, 0, 0, Tr)));

        Assert.Equal(2, _sender.Messages.Count);
        Assert.Equal(new DateOnly(2026, 12, 8), _repository.Recorded[1].AlertDate);
    }

    [Fact]
    public async Task ReferenceIsLastRecordBeforeTurkeyMidnight()
    {
        // 06.12 21:30 UTC = 07.12 00:30 Türkiye → "bugün" 07.12, referans sınırı 07.12 00:00 +03:00.
        await EvaluateAsync(Snapshot(6300m, new DateTimeOffset(2026, 12, 6, 21, 30, 0, TimeSpan.Zero)));

        Assert.Equal(new DateTimeOffset(2026, 12, 7, 0, 0, 0, Tr), Assert.Single(_repository.ReferenceQueries));
        Assert.Equal(new DateOnly(2026, 12, 7), Assert.Single(_repository.Recorded).AlertDate);
    }

    [Fact]
    public async Task NoPreviousDayRecord_DoesNothing()
    {
        _repository.Reference = null;

        await EvaluateAsync(Snapshot(9999m));

        Assert.Empty(_sender.Messages);
    }

    [Theory]
    [InlineData(AlertPriceType.Buy, "6120", true)]    // alış: 6000 → 6120 = +%2
    [InlineData(AlertPriceType.Buy, "6119", false)]
    [InlineData(AlertPriceType.Mid, "6100", false)]   // ortalama: 6050 → (6100+6140)/2=6120 = +%1,16
    public async Task PriceType_SelectsComparedPrice(AlertPriceType priceType, string buy, bool expectAlert)
    {
        _settings.Rules[0].PriceType = priceType;
        var buyPrice = decimal.Parse(buy, System.Globalization.CultureInfo.InvariantCulture);

        await EvaluateAsync(Snapshot(buyPrice + 40m, buy: buyPrice));

        Assert.Equal(expectAlert, _sender.Messages.Count == 1);
    }

    [Fact]
    public async Task SenderDisabled_DoesNotQueryOrSend()
    {
        _sender.IsEnabled = false;

        await EvaluateAsync(Snapshot(6300m));

        Assert.Empty(_repository.ReferenceQueries);
        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public async Task AlertsDisabled_DoesNothing()
    {
        _settings.Enabled = false;

        await EvaluateAsync(Snapshot(6300m));

        Assert.Empty(_repository.ReferenceQueries);
    }

    [Fact]
    public async Task RuleForOtherBankOrMissingCurrency_IsIgnored()
    {
        _settings.Rules.Clear();
        _settings.Rules.Add(new PriceAlertRule { BankCode = "OTHER_BANK", CurrencyCode = "XAU" });
        _settings.Rules.Add(new PriceAlertRule { BankCode = TestData.BankCode, CurrencyCode = "XPT" });

        await EvaluateAsync(Snapshot(6300m));

        Assert.Empty(_repository.ReferenceQueries);
    }

    [Fact]
    public async Task SendFailure_IsNotRecordedAndRetriedNextTime()
    {
        _sender.Exception = new NotificationException("Telegram kapalı");

        await EvaluateAsync(Snapshot(6300m));
        Assert.Empty(_repository.Recorded);

        _sender.Exception = null;
        await EvaluateAsync(Snapshot(6300m, TodayMorning.AddSeconds(10)));
        Assert.Single(_repository.Recorded);
    }
}
