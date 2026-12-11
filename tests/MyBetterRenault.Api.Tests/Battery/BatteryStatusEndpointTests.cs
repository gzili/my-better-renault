using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Battery;

public sealed class BatteryStatusEndpointTests : IClassFixture<ApiFactory>
{
    private static readonly Uri StatusUri = new("/api/battery/status", UriKind.Relative);

    private readonly ApiFactory _factory;

    public BatteryStatusEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("kamereon/battery-status.unplugged.json", """{"batteryLevel":85,"rangeKm":241,"lastUpdateTime":"2026-11-30T14:42:22Z"}""")]
    public async Task Status_returns_mapped_fixture(string fixture, string expectedJson)
    {
        _factory.Runner.ReturnsFixture(fixture);
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(expectedJson, await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData(ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData(ApiErrorCodes.CliUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData(ApiErrorCodes.UpstreamError, HttpStatusCode.BadGateway)]
    [InlineData(ApiErrorCodes.UnexpectedResponse, HttpStatusCode.BadGateway)]
    public async Task Status_maps_renault_error_code_to_problem_details(string code, HttpStatusCode expectedStatus)
    {
        _factory.Runner.Throws(new RenaultException(code, "secret detail VF1AAAAA000000000"));

        var body = await AssertProblemAsync(expectedStatus, code);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aborted_request_cancels_the_cli_call()
    {
        var runnerCancelled = new TaskCompletionSource();
        _factory.Runner.Runs(async cancellationToken =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                runnerCancelled.TrySetResult();
            }

            throw new UnreachableException();
        });
        using var client = _factory.CreateClient();
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.GetAsync(StatusUri, requestCts.Token);
        await WaitUntilAsync(() => _factory.Runner.Calls.Count == 1);
        await requestCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await runnerCancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    private async Task<string> AssertProblemAsync(HttpStatusCode expectedStatus, string expectedCode)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var problem = JsonSerializer.Deserialize<JsonElement>(body);
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        return body;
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
