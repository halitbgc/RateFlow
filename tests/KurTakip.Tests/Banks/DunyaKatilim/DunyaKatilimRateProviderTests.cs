using System.Net;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using KurTakip.Infrastructure.Banks.DunyaKatilim;
using KurTakip.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace KurTakip.Tests.Banks.DunyaKatilim;

public class DunyaKatilimRateProviderTests
{
    private const string BankCode = "DUNYA_KATILIM";
    private const string BankUrl = "https://example.test/RemoteWidget/currencies-subpage?pageId=2921&parentPageId=2921";

    private static readonly DateTimeOffset Now = new(2026, 12, 7, 6, 40, 0, TimeSpan.Zero);

    private static readonly ExchangeRateResponse ParsedResponse = new()
    {
        BankUpdateDate = new DateTimeOffset(2026, 12, 7, 9, 37, 40, TimeSpan.FromHours(3)),
        Rates = [new ExchangeRateItem("USD", "Amerikan doları", 50.8806m, 51.0666m, 0.21m)],
    };

    private static DunyaKatilimRateProvider CreateProvider(HttpMessageHandler handler, FakeExchangeRateParser? parser = null, TimeSpan? timeout = null)
    {
        var httpClient = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(30) };
        var options = Options.Create(new DunyaKatilimOptions { BankCode = BankCode, BankUrl = BankUrl });
        return new DunyaKatilimRateProvider(
            httpClient,
            parser ?? new FakeExchangeRateParser(ParsedResponse),
            options,
            new FakeTimeProvider(Now),
            NullLogger<DunyaKatilimRateProvider>.Instance);
    }

    [Fact]
    public async Task GetRatesAsync_SuccessfulResponse_PassesHtmlToParserAndSetsBankCodeAndFetchedAt()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, "<div class=\"exchange-rate\"></div>");
        var parser = new FakeExchangeRateParser(ParsedResponse);
        var provider = CreateProvider(handler, parser);

        var result = await provider.GetRatesAsync(CancellationToken.None);

        Assert.Equal("<div class=\"exchange-rate\"></div>", parser.LastHtml);
        Assert.Equal(BankCode, result.BankCode);
        Assert.Equal(Now, result.FetchedAt);
        Assert.Equal(ParsedResponse.BankUpdateDate, result.BankUpdateDate);
        Assert.Single(result.Rates);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal(new Uri(BankUrl), handler.LastRequest.RequestUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetRatesAsync_UnsuccessfulStatusCode_ThrowsFetchException(HttpStatusCode statusCode)
    {
        var parser = new FakeExchangeRateParser(ParsedResponse);
        var provider = CreateProvider(StubHttpMessageHandler.Returning(statusCode, "error"), parser);

        var ex = await Assert.ThrowsAsync<ExchangeRateFetchException>(() => provider.GetRatesAsync(CancellationToken.None));

        Assert.Contains(((int)statusCode).ToString(System.Globalization.CultureInfo.InvariantCulture), ex.Message, StringComparison.Ordinal);
        Assert.Null(parser.LastHtml);
    }

    [Fact]
    public async Task GetRatesAsync_EmptyBody_ThrowsFetchException()
    {
        var provider = CreateProvider(StubHttpMessageHandler.Returning(HttpStatusCode.OK, "   "));

        await Assert.ThrowsAsync<ExchangeRateFetchException>(() => provider.GetRatesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetRatesAsync_NetworkError_ThrowsFetchExceptionWithInnerException()
    {
        var provider = CreateProvider(StubHttpMessageHandler.Throwing(new HttpRequestException("Connection refused")));

        var ex = await Assert.ThrowsAsync<ExchangeRateFetchException>(() => provider.GetRatesAsync(CancellationToken.None));

        Assert.IsType<HttpRequestException>(ex.InnerException);
    }

    [Fact]
    public async Task GetRatesAsync_Timeout_ThrowsFetchException()
    {
        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var provider = CreateProvider(handler, timeout: TimeSpan.FromMilliseconds(50));

        var ex = await Assert.ThrowsAsync<ExchangeRateFetchException>(() => provider.GetRatesAsync(CancellationToken.None));

        Assert.Contains("zaman aşımı", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetRatesAsync_CallerCancels_PropagatesOperationCanceledException()
    {
        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var provider = CreateProvider(handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GetRatesAsync(cts.Token));
    }
}
