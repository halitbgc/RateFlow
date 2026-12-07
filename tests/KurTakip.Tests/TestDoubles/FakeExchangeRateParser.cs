using KurTakip.Core.Abstractions;
using KurTakip.Core.Models;

namespace KurTakip.Tests.TestDoubles;

internal sealed class FakeExchangeRateParser(ExchangeRateResponse result) : IExchangeRateParser
{
    public string? LastHtml { get; private set; }

    public ExchangeRateResponse Parse(string html)
    {
        LastHtml = html;
        return result;
    }
}
