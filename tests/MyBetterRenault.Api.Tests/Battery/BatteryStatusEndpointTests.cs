using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Battery;

/// <summary>
/// The battery route over the shared client. What the client does for every query (unusable
/// output, logging, redaction, cancellation status) is covered in depth by HvacStatusEndpointTests.
/// </summary>
public sealed class BatteryStatusEndpointTests : IClassFixture<ApiFactory>
{
    private const string ClientCategory = "MyBetterRenault.Api.Infrastructure.Renault.CliRenaultClient";
    private static readonly Uri StatusUri = new("/api/battery/status", UriKind.Relative);

    private readonly ApiFactory _factory;

    public BatteryStatusEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("battery-status.unplugged.stdout.json", """{"batteryLevel":85,"rangeKm":241,"lastUpdateTime":"2026-11-30T14:42:22Z"}""")]
    [InlineData("battery-status.missing-fields.stdout.json", """{"batteryLevel":null,"rangeKm":null,"lastUpdateTime":"2026-11-30T14:42:22Z"}""")]
    public async Task Status_returns_mapped_fixture(string fixture, string expectedJson)
    {
        _factory.Runner.ReturnsFixture(fixture);
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(expectedJson, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Status_runs_http_get_on_the_v2_battery_status_path_and_never_passes_log()
    {
        _factory.Runner.ReturnsFixture("battery-status.unplugged.stdout.json");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        var args = Assert.Single(_factory.Runner.Calls);
        Assert.Equal(["--json", "http", "get", CliRenaultClient.BatteryStatusPath], args);
        Assert.Equal(
            "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v2/cars/{vin}/battery-status",
            CliRenaultClient.BatteryStatusPath);
        Assert.DoesNotContain("--log", args);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"data": {"attributes": null}}""")]
    [InlineData("""{"data": {"attributes": {"batteryLevel": "full"}}}""")]
    [InlineData("""{"data": {"attributes": {"timestamp": 1}}}""")]
    public async Task Status_with_unusable_output_is_upstream_error(string stdout)
    {
        _factory.Runner.Returns(0, stdout);

        await AssertProblemAsync(HttpStatusCode.BadGateway, ApiErrorCodes.UpstreamError);
    }

    [Theory]
    [InlineData(ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData(ApiErrorCodes.CliUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData(ApiErrorCodes.UpstreamError, HttpStatusCode.BadGateway)]
    public async Task Status_maps_renault_error_code_to_problem_details(string code, HttpStatusCode expectedStatus)
    {
        _factory.Runner.Throws(new RenaultException(code, "secret detail VF1AAAAA000000000"));

        var body = await AssertProblemAsync(expectedStatus, code);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_logs_one_battery_status_entry_with_all_attributes_but_not_the_envelope()
    {
        _factory.Runner.ReturnsFixture("battery-status.unplugged.stdout.json");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("battery-status", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        Assert.Equal(
            """{"timestamp":"2026-11-30T14:42:22Z","batteryLevel":85,"batteryAutonomy":241,"V2L_SystemStatusDisplay":0,"plugStatus":0,"chargingStatus":0.0,"chargingRemainingTime":2,"chargingRemainingTimeLastUpdateDateTime":"2026-11-30T09:03:14Z"}""",
            entry.GetStructuredStateValue("Attributes"));
        Assert.DoesNotContain(_factory.Logs.GetSnapshot(), record =>
            record.Message.Contains("VF1AAAAA000000000", StringComparison.Ordinal));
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

    private IEnumerable<FakeLogRecord> ClientLogs() =>
        _factory.Logs.GetSnapshot().Where(record => record.Category == ClientCategory);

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
