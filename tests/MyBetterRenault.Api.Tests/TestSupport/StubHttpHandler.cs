using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Plays back scripted responses in order and records every request, body included. A request with
/// nothing scripted fails the test.
/// </summary>
internal sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly ConcurrentQueue<Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>>> _responses =
        new();
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    public IReadOnlyList<RecordedRequest> Requests => [.. _requests];

    public void Respond(int status, string body) => Respond((_, _) => Task.FromResult(Response(status, body)));

    public void RespondFixture(string name, int? status = null)
    {
        var fixture = Fixtures.Response(name, status);
        Respond(fixture.Status, fixture.Body);
    }

    public void Respond(Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>> responder) =>
        _responses.Enqueue(responder);

    public void Throw(Exception exception) => Respond((_, _) => Task.FromException<HttpResponseMessage>(exception));

    /// <summary>Holds the response until <paramref name="release"/> completes; signals <paramref name="started"/> on arrival.</summary>
    public void RespondAfter(Task release, TaskCompletionSource started, int status, string body) =>
        Respond(
            async (_, cancellationToken) =>
            {
                started.TrySetResult();
                await release.WaitAsync(cancellationToken);
                return Response(status, body);
            }
        );

    /// <summary>Never answers; signals <paramref name="started"/> and waits for cancellation.</summary>
    public void Hang(TaskCompletionSource started) =>
        Respond(
            async (_, cancellationToken) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            }
        );

    public static HttpResponseMessage Response(int status, string body) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (
            var header in request.Headers.Concat(
                request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>()
            )
        )
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var recorded = new RecordedRequest(request.Method, request.RequestUri!, headers, body);
        _requests.Enqueue(recorded);

        return _responses.TryDequeue(out var respond)
            ? await respond(recorded, cancellationToken)
            : throw new InvalidOperationException($"No response scripted for {request.Method} {request.RequestUri}.");
    }
}

internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri Uri,
    IReadOnlyDictionary<string, string> Headers,
    string? Body
);

/// <summary>Hands out clients only for the names it was given, so a client created under another name fails.</summary>
internal sealed class StubHttpClientFactory(IReadOnlyDictionary<string, HttpMessageHandler> handlers)
    : IHttpClientFactory
{
    public HttpClient CreateClient(string name) =>
        handlers.TryGetValue(name, out var handler)
            ? new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan }
            : throw new InvalidOperationException($"No HTTP client named '{name}' in this test.");
}
