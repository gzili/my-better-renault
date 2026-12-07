using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Hvac;

public sealed class HvacStatusEndpointTests : IClassFixture<ApiFactory>
{
    private const string ClientCategory = "MyBetterRenault.Api.Infrastructure.Renault.CliRenaultClient";
    private static readonly Uri StatusUri = new("/api/hvac/status", UriKind.Relative);

    private readonly ApiFactory _factory;

    public HvacStatusEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("hvac-status.on.stdout.json", """{"state":"on","lastUpdateTime":"2026-12-01T06:24:22Z","outsideTemperature":-5,"socThreshold":15}""")]
    [InlineData("hvac-status.off.stdout.json", """{"state":"off","lastUpdateTime":"2026-11-30T14:06:31Z","outsideTemperature":-4,"socThreshold":15}""")]
    [InlineData("hvac-status.unknown-value.stdout.json", """{"state":"unknown","lastUpdateTime":"2026-12-01T06:24:22Z","outsideTemperature":-5,"socThreshold":15}""")]
    [InlineData("hvac-status.missing-fields.stdout.json", """{"state":"on","lastUpdateTime":"2026-12-01T06:24:22Z","outsideTemperature":null,"socThreshold":null}""")]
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
    public async Task Status_runs_http_get_on_the_hvac_status_path_and_never_passes_log()
    {
        _factory.Runner.ReturnsFixture("hvac-status.on.stdout.json");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        var args = Assert.Single(_factory.Runner.Calls);
        Assert.Equal(["--json", "http", "get", CliRenaultClient.HvacStatusPath], args);
        Assert.Equal(
            "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status",
            CliRenaultClient.HvacStatusPath);
        Assert.DoesNotContain("--log", args);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"data": null}""")]
    [InlineData("""{"data": {}}""")]
    [InlineData("""{"data": {"attributes": null}}""")]
    [InlineData("""{"data": {"attributes": {"hvacStatus": 1}}}""")]
    [InlineData("""{"data": {"attributes": {"internalTemperature": "cold"}}}""")]
    public async Task Status_with_unusable_output_is_upstream_error(string stdout)
    {
        _factory.Runner.Returns(0, stdout);

        await AssertProblemAsync(HttpStatusCode.BadGateway, ApiErrorCodes.UpstreamError);
    }

    [Fact]
    public async Task Status_with_non_zero_exit_is_upstream_error()
    {
        _factory.Runner.Returns(1, stderr: "Error: car VF1AAAAA000000000 not reachable");

        var body = await AssertProblemAsync(HttpStatusCode.BadGateway, ApiErrorCodes.UpstreamError);

        Assert.DoesNotContain("VF1AAAAA000000000", body, StringComparison.Ordinal);
        Assert.DoesNotContain("not reachable", body, StringComparison.Ordinal);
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
    public async Task Unexpected_exception_is_internal_without_details()
    {
        _factory.Runner.Throws(new InvalidOperationException("secret detail"));

        var body = await AssertProblemAsync(HttpStatusCode.InternalServerError, ApiErrorCodes.Internal);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_logs_one_information_entry_per_cli_call()
    {
        _factory.Runner.ReturnsFixture("hvac-status.on.stdout.json");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("hvac-status", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        Assert.Null(entry.GetStructuredStateValue("Temperature"));
        Assert.NotNull(entry.GetStructuredStateValue("ElapsedMs"));
        Assert.NotNull(entry.GetStructuredStateValue("CliDurationMs"));
        Assert.DoesNotContain(ClientLogs(), record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Status_logs_renault_attributes_as_received_but_not_the_envelope()
    {
        _factory.Runner.ReturnsFixture("hvac-status.on.stdout.json");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal(
            """{"internalTemperature":-5.0,"hvacStatus":"on","socThreshold":15.0,"lastUpdateTime":"2026-12-01T06:24:22Z"}""",
            entry.GetStructuredStateValue("Attributes"));
        AssertVinNeverLogged();
    }

    [Fact]
    public async Task Status_logs_attributes_the_mapping_does_not_know()
    {
        _factory.Runner.Returns(0, """{"data": {"id": "VF1AAAAA000000000", "attributes": {"hvacStatus": "on", "newField": [1, 2]}}}""");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("""{"hvacStatus":"on","newField":[1,2]}""", entry.GetStructuredStateValue("Attributes"));
    }

    [Fact]
    public async Task Status_redacts_logged_attributes()
    {
        _factory.Runner.Returns(0, """{"data": {"attributes": {"hvacStatus": "on", "vin": "VF1AAAAA000000000"}}}""");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertVinNeverLogged();
    }

    [Fact]
    public async Task Failed_call_logs_exit_code_and_redacted_stderr()
    {
        _factory.Runner.Returns(1, stderr: "Error: car VF1AAAAA000000000 not reachable");

        await AssertProblemAsync(HttpStatusCode.BadGateway, ApiErrorCodes.UpstreamError);

        var info = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("1", info.GetStructuredStateValue("ExitCode"));
        Assert.Equal(ApiErrorCodes.UpstreamError, info.GetStructuredStateValue("ErrorCode"));
        var warning = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("Error: car [VIN] not reachable", warning.GetStructuredStateValue("Stderr"));
        Assert.Null(info.GetStructuredStateValue("Attributes"));
        AssertVinNeverLogged();
    }

    [Fact]
    public async Task Unusable_output_logs_only_length_and_redacted_start()
    {
        var stdout = "VF1AAAAA000000000 " + new string('x', 500);
        _factory.Runner.Returns(0, stdout);

        await AssertProblemAsync(HttpStatusCode.BadGateway, ApiErrorCodes.UpstreamError);

        var warning = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("518", warning.GetStructuredStateValue("StdoutLength"));
        Assert.Equal(201, warning.GetStructuredStateValue("StdoutStart")!.Length); // 200 + "…"
        Assert.StartsWith("[VIN] xxx", warning.GetStructuredStateValue("StdoutStart"), StringComparison.Ordinal);
        Assert.Equal(ApiErrorCodes.UpstreamError, Assert.Single(ClientLogs(), r => r.Level == LogLevel.Information).GetStructuredStateValue("ErrorCode"));
        AssertVinNeverLogged();
    }

    [Fact]
    public async Task Runner_error_is_logged_with_its_code_and_no_exit_code()
    {
        _factory.Runner.Throws(new RenaultException(ApiErrorCodes.UpstreamTimeout, "timed out"));

        await AssertProblemAsync(HttpStatusCode.GatewayTimeout, ApiErrorCodes.UpstreamTimeout);

        var info = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Null(info.GetStructuredStateValue("ExitCode"));
        Assert.Equal(ApiErrorCodes.UpstreamTimeout, info.GetStructuredStateValue("ErrorCode"));
    }

    [Fact]
    public async Task Aborted_request_cancels_the_cli_call_without_an_error()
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
        var recorder = new FinalStatusRecorder();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(recorder)));
        using var client = factory.CreateClient();
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.GetAsync(StatusUri, requestCts.Token);
        await WaitUntilAsync(() => _factory.Runner.Calls.Count == 1);
        await requestCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await runnerCancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(StatusCodes.Status499ClientClosedRequest, await recorder.FinalStatus.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.DoesNotContain(factory.Services.GetFakeLogCollector().GetSnapshot(), record => record.Level >= LogLevel.Error);
    }

    private IEnumerable<FakeLogRecord> ClientLogs() =>
        _factory.Logs.GetSnapshot().Where(record => record.Category == ClientCategory);

    private void AssertVinNeverLogged() =>
        Assert.DoesNotContain(_factory.Logs.GetSnapshot(), record =>
            record.Message.Contains("VF1AAAAA000000000", StringComparison.Ordinal)
            || (record.StructuredState ?? []).Any(pair => pair.Value?.Contains("VF1AAAAA000000000", StringComparison.Ordinal) == true));

    private async Task<string> AssertProblemAsync(HttpStatusCode expectedStatus, string expectedCode)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var problem = JsonSerializer.Deserialize<JsonElement>(body);
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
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

    /// <summary>Outermost middleware: records the status the pipeline finally set.</summary>
    private sealed class FinalStatusRecorder : IStartupFilter
    {
        private readonly TaskCompletionSource<int> _finalStatus = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<int> FinalStatus => _finalStatus.Task;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                try
                {
                    await nextMiddleware(context);
                }
                finally
                {
                    _finalStatus.TrySetResult(context.Response.StatusCode);
                }
            });
            next(app);
        };
    }
}
