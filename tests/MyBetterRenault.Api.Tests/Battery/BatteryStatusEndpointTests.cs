using System.Net;
using System.Text.Json;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Battery;

/// <summary>
/// The battery status endpoint end to end, through the native client and the simulated Renault.
/// Renault failure scenarios are covered once, on HVAC status (HvacStatusEndpointTests).
/// </summary>
public sealed class BatteryStatusEndpointTests : IAsyncDisposable
{
    private static readonly Uri StatusUri = new("/api/battery/status", UriKind.Relative);

    private readonly ApiFactory _factory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Status_returns_the_mapped_unplugged_capture()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            """{"batteryLevel":85,"rangeKm":241,"lastUpdateTime":"2026-11-30T14:42:22Z"}""",
            await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Both_status_reads_reach_kamereon_at_the_same_time()
    {
        _factory.WriteRenaultState("""{ "latencyMs": 500 }""");
        using var client = _factory.CreateClient();

        var battery = client.GetAsync(StatusUri, Ct);
        var hvac = client.GetAsync(new Uri("/api/hvac/status", UriKind.Relative), Ct);
        await WaitUntilAsync(() => _factory.KamereonRequests.Count == 2);

        // Both were sent before either was answered: nothing serializes the reads.
        Assert.All(_factory.KamereonRequests, request => Assert.False(request.Outcome.IsCompleted));
        using var batteryResponse = await battery;
        using var hvacResponse = await hvac;
        Assert.Equal(HttpStatusCode.OK, batteryResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, hvacResponse.StatusCode);
        Assert.Single(_factory.GigyaRequests);
    }

    [Theory]
    [InlineData(ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData(ApiErrorCodes.RenaultNotConfigured, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData(ApiErrorCodes.UpstreamError, HttpStatusCode.BadGateway)]
    [InlineData(ApiErrorCodes.UnexpectedResponse, HttpStatusCode.BadGateway)]
    public async Task Status_maps_renault_error_code_to_problem_details(string code, HttpStatusCode expectedStatus)
    {
        using var factory = _factory.WithRenaultClient(
            new ThrowingRenaultClient(new RenaultException(code, "secret detail VF1AAAAA000000000")));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(code, JsonSerializer.Deserialize<JsonElement>(body).GetProperty("code").GetString());
        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aborted_request_cancels_the_renault_request()
    {
        using var client = _factory.CreateClient();
        // Caches the JWT, so the slow request below is Kamereon's.
        (await client.GetAsync(StatusUri, Ct)).Dispose();
        _factory.WriteRenaultState("""{ "latencyMs": 60000 }""");
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.GetAsync(StatusUri, requestCts.Token);
        await WaitUntilAsync(() => _factory.KamereonRequests.Count == 2);
        await requestCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Equal(RequestOutcome.Cancelled, await _factory.KamereonRequests[1].Outcome.WaitAsync(TimeSpan.FromSeconds(10), Ct));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
