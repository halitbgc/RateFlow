using System.Net;

namespace KurTakip.Tests.TestDoubles;

/// <summary>Gerçek ağa çıkmadan HttpClient yanıtlarını taklit eder.</summary>
internal sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
{
    public int CallCount { get; private set; }

    public HttpRequestMessage? LastRequest { get; private set; }

    public static StubHttpMessageHandler Returning(HttpStatusCode statusCode, string content = "") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(content, System.Text.Encoding.UTF8, "text/html"),
        }));

    public static StubHttpMessageHandler Throwing(Exception exception) =>
        new((_, _) => Task.FromException<HttpResponseMessage>(exception));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        LastRequest = request;
        return handler(request, cancellationToken);
    }
}
