using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Hvac;

/// <summary>The HVAC commands end to end, through the native client and the simulated Renault.</summary>
public sealed class HvacCommandEndpointTests : IAsyncDisposable
{
    private static readonly string ClientCategory = typeof(HttpRenaultClient).FullName!;
    private static readonly Uri StatusUri = new("/api/hvac/status", UriKind.Relative);
    private static readonly Uri StartUri = new("/api/hvac/start", UriKind.Relative);
    private static readonly Uri StopUri = new("/api/hvac/stop", UriKind.Relative);

    private readonly ApiFactory _factory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    // The simulator accepts only the contract's body with a temperature of 18–25, so a 202 means
    // the temperature reached Renault as sent.
    [Theory]
    [InlineData("18")]
    [InlineData("21")]
    [InlineData("25")]
    public async Task Start_turns_the_car_on_and_returns_accepted(string temperature)
    {
        _factory.WriteRenaultState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StartUri, Json($$"""{"temperature":{{temperature}}}"""), Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("on", await HvacStateAsync(client));
    }

    [Fact]
    public async Task Stop_turns_the_car_off_and_returns_accepted()
    {
        _factory.WriteRenaultState("""{ "hvac": "on", "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StopUri, content: null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("off", await HvacStateAsync(client));
    }

    [Fact]
    public async Task Command_recovers_invisibly_when_kamereon_rejects_the_jwt()
    {
        _factory.WriteRenaultState(
            """
            {
              "latencyMs": 0,
              "confirmAfterSeconds": 0,
              "failNext": [
                {
                  "service": "kamereon",
                  "status": 401,
                  "fixture": "upstream/kamereon/unauthorized.json"
                }
              ]
            }
            """
        );
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StartUri, Json("""{"temperature":21}"""), Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(2, _factory.GigyaRequests.Count);
        Assert.Equal("on", await HvacStateAsync(client));
    }

    [Fact]
    public async Task Command_is_auth_required_when_gigya_rejects_the_login_token()
    {
        _factory.WriteRenaultState(
            """
            {
              "latencyMs": 0,
              "failNext": [
                {
                  "service": "gigya",
                  "status": 200,
                  "fixture": "upstream/gigya/get-jwt.403005.json"
                }
              ]
            }
            """
        );

        await AssertCommandProblemAsync(
            _factory,
            "start",
            HttpStatusCode.ServiceUnavailable,
            ApiErrorCodes.AuthRequired
        );

        Assert.Empty(_factory.KamereonRequests);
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
            StartUri,
            new StringContent("""{"temperature":21}""", Encoding.UTF8, "text/plain"),
            Ct
        );

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(_factory.KamereonRequests);
    }

    [Fact]
    public async Task Start_without_body_or_content_type_is_validation()
    {
        await AssertStartProblemAsync(content: null, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("start", ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData("start", ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData("start", ApiErrorCodes.RenaultNotConfigured, HttpStatusCode.ServiceUnavailable)]
    [InlineData("start", ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData("start", ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData("stop", ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData("stop", ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData("stop", ApiErrorCodes.RenaultNotConfigured, HttpStatusCode.ServiceUnavailable)]
    [InlineData("stop", ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData("stop", ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    public async Task Command_maps_renault_error_code_to_problem_details(
        string command,
        string code,
        HttpStatusCode expectedStatus
    )
    {
        using var factory = _factory.WithRenaultClient(
            new ThrowingRenaultClient(new RenaultException(code, "secret detail"))
        );

        var body = await AssertCommandProblemAsync(factory, command, expectedStatus, code);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("start", "on")]
    [InlineData("stop", "off")]
    public async Task Command_is_not_cancelled_when_the_client_disconnects(string command, string expectedHvac)
    {
        var initialHvac = expectedHvac == "on" ? "off" : "on";
        _factory.WriteRenaultState($$"""{ "hvac": "{{initialHvac}}", "latencyMs": 1000, "confirmAfterSeconds": 0 }""");
        using var client = _factory.CreateClient();
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.PostAsync(CommandUri(command), CommandBody(command), requestCts.Token);
        await WaitUntilAsync(() => _factory.KamereonRequests.Count == 1);
        await requestCts.CancelAsync();
        try
        {
            using var response = await request; // the outcome on the client side does not matter
        }
        catch (OperationCanceledException) { }

        // The command's Kamereon request ran to completion, and Renault took it.
        Assert.Equal(
            RequestOutcome.Answered,
            await _factory.KamereonRequests[0].Outcome.WaitAsync(TimeSpan.FromSeconds(10), Ct)
        );
        await WaitUntilAsync(() => ClientLogs().Any(record => record.Level == LogLevel.Information));
        var entry = Assert.Single(ClientLogs(), record => record.Level == LogLevel.Information);
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        var state = JsonSerializer.Deserialize<JsonElement>(_factory.Renault.ReadState());
        Assert.Equal(expectedHvac, state.GetProperty("hvac").GetString());
    }

    private static Uri CommandUri(string command) => command == "start" ? StartUri : StopUri;

    private static StringContent? CommandBody(string command) =>
        command == "start" ? Json("""{"temperature":21}""") : null;

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private IEnumerable<FakeLogRecord> ClientLogs() =>
        _factory.Logs.GetSnapshot().Where(record => record.Category == ClientCategory);

    private static async Task<string?> HvacStateAsync(HttpClient client)
    {
        using var response = await client.GetAsync(StatusUri, Ct);
        response.EnsureSuccessStatusCode();
        return JsonSerializer
            .Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct))
            .GetProperty("state")
            .GetString();
    }

    private async Task<JsonElement> AssertStartProblemAsync(HttpContent? content, HttpStatusCode expectedStatus)
    {
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync(StartUri, content, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(ApiErrorCodes.Validation, problem.GetProperty("code").GetString());
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.Empty(_factory.GigyaRequests);
        Assert.Empty(_factory.KamereonRequests);
        return problem;
    }

    private static async Task<string> AssertCommandProblemAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string command,
        HttpStatusCode expectedStatus,
        string expectedCode
    )
    {
        using var client = factory.CreateClient();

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
