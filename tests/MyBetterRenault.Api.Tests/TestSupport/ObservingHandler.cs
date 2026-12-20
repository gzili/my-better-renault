using System.Collections.Concurrent;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>Records the requests one of the API's Renault clients sends, and how each ended.</summary>
internal sealed class ObservingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly ConcurrentQueue<ObservedRequest> _requests = new();

    public IReadOnlyList<ObservedRequest> Requests => [.. _requests];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var observed = new ObservedRequest(request.Method, request.RequestUri?.AbsolutePath ?? "");
        _requests.Enqueue(observed);
        // Cancellation is read from the token, not the exception: TestServer answers an aborted
        // request with a response instead of throwing.
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            observed.End(
                cancellationToken.IsCancellationRequested ? RequestOutcome.Cancelled : RequestOutcome.Answered
            );
            return response;
        }
        catch
        {
            observed.End(cancellationToken.IsCancellationRequested ? RequestOutcome.Cancelled : RequestOutcome.Failed);
            throw;
        }
    }
}

internal enum RequestOutcome
{
    Answered,
    Cancelled,
    Failed,
}

internal sealed class ObservedRequest(HttpMethod method, string path)
{
    private readonly TaskCompletionSource<RequestOutcome> _outcome = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    public HttpMethod Method { get; } = method;

    public string Path { get; } = path;

    public Task<RequestOutcome> Outcome => _outcome.Task;

    public void End(RequestOutcome outcome) => _outcome.TrySetResult(outcome);
}
