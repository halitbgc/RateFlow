using KurTakip.Core.Abstractions;
using KurTakip.Core.Entities;
using KurTakip.Core.Models;

namespace KurTakip.Tests.TestDoubles;

internal sealed class InMemoryPriceAlertRepository : IPriceAlertRepository
{
    public CurrencyRateSnapshot? Reference { get; set; }

    public List<DateTimeOffset> ReferenceQueries { get; } = [];

    public List<PriceAlert> Recorded { get; } = [];

    public Task<CurrencyRateSnapshot?> GetLastRateBeforeAsync(string bankCode, string currencyCode, DateTimeOffset before, CancellationToken cancellationToken)
    {
        ReferenceQueries.Add(before);
        return Task.FromResult(Reference is not null && Reference.BankUpdateDate < before ? Reference : null);
    }

    public Task<bool> IsAlertSentAsync(string bankCode, string currencyCode, AlertDirection direction, DateOnly alertDate, CancellationToken cancellationToken) =>
        Task.FromResult(Recorded.Any(a => a.BankCode == bankCode && a.CurrencyCode == currencyCode && a.Direction == direction && a.AlertDate == alertDate));

    public Task<bool> RecordAlertAsync(PriceAlert alert, DateTimeOffset sentAt, CancellationToken cancellationToken)
    {
        Recorded.Add(alert);
        return Task.FromResult(true);
    }
}

internal sealed class FakeNotificationSender : INotificationSender
{
    public bool IsEnabled { get; set; } = true;

    public List<string> Messages { get; } = [];

    public Exception? Exception { get; set; }

    public Task SendAsync(string htmlMessage, CancellationToken cancellationToken)
    {
        if (Exception is not null)
        {
            return Task.FromException(Exception);
        }

        Messages.Add(htmlMessage);
        return Task.CompletedTask;
    }
}
