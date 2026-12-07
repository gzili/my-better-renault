using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Hvac;

public sealed class HvacCommandEndpointTests : IClassFixture<ApiFactory>
{
    private const string ClientCategory = "MyBetterRenault.Api.Infrastructure.Renault.CliRenaultClient";
    private static readonly Uri StartUri = new("/api/hvac/start", UriKind.Relative);
    private static readonly Uri StopUri = new("/api/hvac/stop", UriKind.Relative);

    private readonly ApiFactory _factory;

    public HvacCommandEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("18")]
    [InlineData("21")]
    [InlineData("25")]
    public async Task Start_runs_hvac_start_with_the_temperature_and_returns_accepted(string temperature)
    {
        _factory.Runner.Returns(0, "{}");
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StartUri, Json($$"""{"temperature":{{temperature}}}"""), Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Ct));
        var args = Assert.Single(_factory.Runner.Calls);
        Assert.Equal(["--json", "hvac", "start", "--temperature", temperature], args);
    }

    [Fact]
    public async Task Stop_runs_hvac_cancel_and_returns_accepted()
    {
        _factory.Runner.Returns(0, "{}");
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StopUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Ct));
        var args = Assert.Single(_factory.Runner.Calls);
        Assert.Equal(["--json", "hvac", "cancel"], args);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"unexpected": true}""")]
    public async Task Command_ignores_stdout_when_the_cli_exits_zero(string stdout)
    {
        _factory.Runner.Returns(0, stdout);
        _factory.Runner.Returns(0, stdout);
        using var client = _factory.CreateClient();

        using var start = await client.PostAsync(StartUri, Json("""{"temperature":21}"""), Ct);
        using var stop = await client.PostAsync(StopUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, stop.StatusCode);
        Assert.DoesNotContain(ClientLogs(), record => record.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData("""{"temperature":17}""")]
    [InlineData("""{"temperature":26}""")]
    [InlineData("""{"temperature":0}""")]
    [InlineData("""{}""")]
    public async Task Start_with_out_of_range_or_missing_temperature_is_validation_with_errors(string body)
    {
        var problem = await AssertStartProblemAsync(Json(body), HttpStatusCode.BadRequest);

        var error = Assert.Single(problem.GetProperty("errors").EnumerateObject());
        // The validator keys errors by the record parameter name ("Temperature"); our UI never
        // shows these, so the casing is not part of the contract.
        Assert.Equal("temperature", error.Name, ignoreCase: true);
    }

    [Theory]
    [InlineData("""{"temperature":21.5}""")]
    [InlineData("""{"temperature":"21"}""")]
    [InlineData("""{"temperature":null}""")]
    [InlineData("""{"temperature":}""")]
    [InlineData("""not json""")]
    [InlineData("""null""")]
    [InlineData("")]
    public async Task Start_with_unbindable_body_is_validation(string body)
    {
        await AssertStartProblemAsync(Json(body), HttpStatusCode.BadRequest);
    }

    // Guards the SPA fallback: an /api catch-all endpoint would turn this into a 404.
    [Fact]
    public async Task Start_without_json_content_type_is_unsupported_media_type()
    {
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(
            StartUri, new StringContent("""{"temperature":21}""", Encoding.UTF8, "text/plain"), Ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(_factory.Runner.Calls);
    }

    [Fact]
    public async Task Start_without_body_or_content_type_is_validation()
    {
        await AssertStartProblemAsync(content: null, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("stop")]
    public async Task Command_with_non_zero_exit_is_upstream_error(string command)
    {
        _factory.Runner.Returns(1, stderr: "Error: car VF1AAAAA000000000 not reachable");

        var body = await AssertCommandProblemAsync(command, HttpStatusCode.BadGateway, ApiErrorCodes.UpstreamError);

        Assert.DoesNotContain("not reachable", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("start", ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData("start", ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData("start", ApiErrorCodes.CliUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData("start", ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData("start", ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData("stop", ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData("stop", ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData("stop", ApiErrorCodes.CliUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData("stop", ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData("stop", ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    public async Task Command_maps_renault_error_code_to_problem_details(
        string command, string code, HttpStatusCode expectedStatus)
    {
        _factory.Runner.Throws(new RenaultException(code, "secret detail"));

        var body = await AssertCommandProblemAsync(command, expectedStatus, code);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_logs_one_information_entry_with_the_temperature()
    {
        _factory.Runner.Returns(0, "{}");
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StartUri, Json("""{"temperature":21}"""), Ct);

        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("hvac-start", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("21", entry.GetStructuredStateValue("Temperature"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        Assert.Null(entry.GetStructuredStateValue("Attributes"));
    }

    [Fact]
    public async Task Stop_logs_one_information_entry_without_a_temperature()
    {
        _factory.Runner.Returns(0, "{}");
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StopUri, content: null, Ct);

        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("hvac-stop", entry.GetStructuredStateValue("Operation"));
        Assert.Null(entry.GetStructuredStateValue("Temperature"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("stop")]
    public async Task Command_is_not_cancelled_when_the_client_disconnects(string command)
    {
        var runnerToken = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _factory.Runner.Runs(async cancellationToken =>
        {
            runnerToken.TrySetResult(cancellationToken);
            await release.Task;
            return new CliResult(0, "{}", "", TimeSpan.FromMilliseconds(5));
        });
        using var client = _factory.CreateClient();
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.PostAsync(CommandUri(command), CommandBody(command), requestCts.Token);
        var token = await runnerToken.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await requestCts.CancelAsync();
        release.SetResult();
        try
        {
            using var response = await request; // the outcome on the client side does not matter
        }
        catch (OperationCanceledException)
        {
        }

        // The runner can never be told to stop, so the command ran to completion.
        Assert.False(token.CanBeCanceled);
        await WaitUntilAsync(() => ClientLogs().Any(record => record.Level == LogLevel.Information));
        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
    }

    private static Uri CommandUri(string command) => command == "start" ? StartUri : StopUri;

    private static StringContent? CommandBody(string command) =>
        command == "start" ? Json("""{"temperature":21}""") : null;

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private IEnumerable<FakeLogRecord> ClientLogs() =>
        _factory.Logs.GetSnapshot().Where(record => record.Category == ClientCategory);

    private async Task<JsonElement> AssertStartProblemAsync(HttpContent? content, HttpStatusCode expectedStatus)
    {
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StartUri, content, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(ApiErrorCodes.Validation, problem.GetProperty("code").GetString());
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.Empty(_factory.Runner.Calls);
        return problem;
    }

    private async Task<string> AssertCommandProblemAsync(string command, HttpStatusCode expectedStatus, string expectedCode)
    {
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(CommandUri(command), CommandBody(command), Ct);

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
}
