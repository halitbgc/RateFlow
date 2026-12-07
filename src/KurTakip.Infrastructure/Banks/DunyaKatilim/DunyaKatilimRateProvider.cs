using System.Diagnostics;
using System.Net;
using KurTakip.Core.Abstractions;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KurTakip.Infrastructure.Banks.DunyaKatilim;

/// <summary>
/// Dünya Katılım'ın kur tablosunu HTML olarak döndüren endpoint'ten veriyi çeker
/// ve ayrıştırmayı <see cref="IExchangeRateParser"/>'a bırakır.
/// </summary>
/// <remarks>
/// HttpClient, IHttpClientFactory tarafından typed client olarak sağlanır.
/// İstek/yanıt başlıkları ve cookie'ler hiçbir zaman loglanmaz.
/// </remarks>
public sealed partial class DunyaKatilimRateProvider : IExchangeRateProvider
{
    private readonly HttpClient _httpClient;
    private readonly IExchangeRateParser _parser;
    private readonly DunyaKatilimOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DunyaKatilimRateProvider> _logger;

    public DunyaKatilimRateProvider(
        HttpClient httpClient,
        [FromKeyedServices(DunyaKatilimServiceCollectionExtensions.ServiceKey)] IExchangeRateParser parser,
        IOptions<DunyaKatilimOptions> options,
        TimeProvider timeProvider,
        ILogger<DunyaKatilimRateProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _httpClient = httpClient;
        _parser = parser;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public string BankCode => _options.BankCode;

    public async Task<ExchangeRateResponse> GetRatesAsync(CancellationToken cancellationToken)
    {
        var fetchedAt = _timeProvider.GetUtcNow();
        var html = await FetchHtmlAsync(cancellationToken).ConfigureAwait(false);

        var response = _parser.Parse(html);

        return response with { BankCode = BankCode, FetchedAt = fetchedAt };
    }

    private async Task<string> FetchHtmlAsync(CancellationToken cancellationToken)
    {
        var requestUri = new Uri(_options.BankUrl);
        LogSendingRequest(_logger, BankCode, requestUri);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var response = await _httpClient
                .GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                LogUnsuccessfulStatus(_logger, BankCode, (int)response.StatusCode, stopwatch.ElapsedMilliseconds);
                throw new ExchangeRateFetchException(
                    $"{BankCode}: Banka HTTP {(int)response.StatusCode} ({response.StatusCode}) döndürdü.");
            }

            // Charset, Content-Type başlığından okunur (banka utf-8 döndürüyor).
            var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(html))
            {
                LogEmptyResponse(_logger, BankCode);
                throw new ExchangeRateFetchException($"{BankCode}: Banka boş yanıt döndürdü.");
            }

            LogRequestSucceeded(_logger, BankCode, (int)response.StatusCode, html.Length, stopwatch.ElapsedMilliseconds);
            return html;
        }
        catch (HttpRequestException ex)
        {
            LogRequestFailed(_logger, ex, BankCode, stopwatch.ElapsedMilliseconds);
            var status = ex.StatusCode is HttpStatusCode code ? $" (HTTP {(int)code})" : string.Empty;
            throw new ExchangeRateFetchException($"{BankCode}: Bankaya bağlanılamadı{status}: {ex.Message}", ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Çağıran iptal etmediyse bu HttpClient.Timeout kaynaklı zaman aşımıdır.
            LogRequestTimedOut(_logger, BankCode, _httpClient.Timeout.TotalSeconds);
            throw new ExchangeRateFetchException(
                $"{BankCode}: Banka isteği {_httpClient.Timeout.TotalSeconds} saniyede zaman aşımına uğradı.", ex);
        }
    }

    [LoggerMessage(EventId = 1100, Level = LogLevel.Information,
        Message = "{BankCode}: Bankaya HTTP isteği gönderiliyor: GET {RequestUri}")]
    private static partial void LogSendingRequest(ILogger logger, string bankCode, Uri requestUri);

    [LoggerMessage(EventId = 1101, Level = LogLevel.Information,
        Message = "{BankCode}: HTTP isteği başarılı. Durum: {StatusCode}, Uzunluk: {ContentLength} karakter, Süre: {ElapsedMs} ms")]
    private static partial void LogRequestSucceeded(ILogger logger, string bankCode, int statusCode, int contentLength, long elapsedMs);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Warning,
        Message = "{BankCode}: HTTP isteği başarısız durum kodu döndürdü. Durum: {StatusCode}, Süre: {ElapsedMs} ms")]
    private static partial void LogUnsuccessfulStatus(ILogger logger, string bankCode, int statusCode, long elapsedMs);

    [LoggerMessage(EventId = 1103, Level = LogLevel.Warning,
        Message = "{BankCode}: HTTP isteği başarısız. Süre: {ElapsedMs} ms")]
    private static partial void LogRequestFailed(ILogger logger, Exception exception, string bankCode, long elapsedMs);

    [LoggerMessage(EventId = 1104, Level = LogLevel.Warning,
        Message = "{BankCode}: HTTP isteği {TimeoutSeconds} saniyede zaman aşımına uğradı")]
    private static partial void LogRequestTimedOut(ILogger logger, string bankCode, double timeoutSeconds);

    [LoggerMessage(EventId = 1105, Level = LogLevel.Warning,
        Message = "{BankCode}: Banka boş yanıt döndürdü")]
    private static partial void LogEmptyResponse(ILogger logger, string bankCode);
}
