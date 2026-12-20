using System.Net;
using System.Text;
using System.Text.Json;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Battery;

/// <summary>Reading and changing the battery levels end to end, through the native client and the simulated Renault.</summary>
public sealed class BatteryLevelsEndpointTests : IAsyncDisposable
{
    private static readonly Uri LevelsUri = new("/api/battery/levels", UriKind.Relative);

    private readonly ApiFactory _factory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Levels_returns_the_mapped_capture()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(LevelsUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        JsonAssert.Equal(
            """{"reserveLevel":15,"chargeLimit":80,"lastUpdateTime":"2026-12-07T20:31:44Z"}""",
            await response.Content.ReadAsStringAsync(Ct)
        );
    }

    [Theory]
    [InlineData(15, 55)]
    [InlineData(20, 80)]
    [InlineData(45, 100)]
    public async Task Setting_the_levels_changes_the_car_and_returns_accepted(int reserveLevel, int chargeLimit)
    {
        _factory.WriteRenaultState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        using var client = _factory.CreateClient();

        using var response = await client.PutAsync(LevelsUri, Levels(reserveLevel, chargeLimit), Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Ct));
        using var after = await client.GetAsync(LevelsUri, Ct);
        JsonAssert.Equal(
            $$"""
            {
              "reserveLevel": {{reserveLevel}},
              "chargeLimit": {{chargeLimit}},
              "lastUpdateTime": "2026-12-12T08:00:00Z"
            }
            """,
            await after.Content.ReadAsStringAsync(Ct)
        );
    }

    [Theory]
    [InlineData("""{"reserveLevel":10,"chargeLimit":80}""", "reserveLevel")]
    [InlineData("""{"reserveLevel":50,"chargeLimit":80}""", "reserveLevel")]
    [InlineData("""{"reserveLevel":17,"chargeLimit":80}""", "reserveLevel")]
    [InlineData("""{"chargeLimit":80}""", "reserveLevel")]
    [InlineData("""{"reserveLevel":20,"chargeLimit":50}""", "chargeLimit")]
    [InlineData("""{"reserveLevel":20,"chargeLimit":105}""", "chargeLimit")]
    [InlineData("""{"reserveLevel":20,"chargeLimit":72}""", "chargeLimit")]
    [InlineData("""{"reserveLevel":20}""", "chargeLimit")]
    public async Task A_level_out_of_range_off_the_step_or_missing_is_validation_with_an_error_for_it(
        string body,
        string field
    )
    {
        var problem = await AssertValidationAsync(body);

        var error = Assert.Single(problem.GetProperty("errors").EnumerateObject());
        Assert.Equal(field, error.Name, ignoreCase: true);
    }

    [Theory]
    [InlineData("""{"reserveLevel":20.5,"chargeLimit":80}""")]
    [InlineData("""{"reserveLevel":"20","chargeLimit":80}""")]
    [InlineData("""{"reserveLevel":20,"chargeLimit":null}""")]
    [InlineData("null")]
    [InlineData("")]
    public async Task An_unbindable_body_is_validation(string body) => await AssertValidationAsync(body);

    [Theory]
    [InlineData("GET", ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData("GET", ApiErrorCodes.UnexpectedResponse, HttpStatusCode.BadGateway)]
    [InlineData("PUT", ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData("PUT", ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    public async Task Renault_error_codes_become_problem_details(
        string method,
        string code,
        HttpStatusCode expectedStatus
    )
    {
        using var factory = _factory.WithRenaultClient(
            new ThrowingRenaultClient(new RenaultException(code, "secret detail"))
        );
        using var client = factory.CreateClient();

        using var response =
            method == "GET"
                ? await client.GetAsync(LevelsUri, Ct)
                : await client.PutAsync(LevelsUri, Levels(20, 80), Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(code, JsonSerializer.Deserialize<JsonElement>(body).GetProperty("code").GetString());
        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_aborted_read_cancels_the_renault_request()
    {
        using var client = _factory.CreateClient();
        // Caches the JWT, so the slow request below is Kamereon's.
        (await client.GetAsync(LevelsUri, Ct)).Dispose();
        _factory.WriteRenaultState("""{ "latencyMs": 60000 }""");
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.GetAsync(LevelsUri, requestCts.Token);
        await WaitUntilAsync(() => _factory.KamereonRequests.Count == 2);
        await requestCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Equal(
            RequestOutcome.Cancelled,
            await _factory.KamereonRequests[1].Outcome.WaitAsync(TimeSpan.FromSeconds(10), Ct)
        );
    }

    [Fact]
    public async Task Setting_the_levels_is_not_cancelled_when_the_client_disconnects()
    {
        _factory.WriteRenaultState("""{ "latencyMs": 1000, "confirmAfterSeconds": 0 }""");
        using var client = _factory.CreateClient();
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.PutAsync(LevelsUri, Levels(20, 90), requestCts.Token);
        await WaitUntilAsync(() => _factory.KamereonRequests.Count == 1);
        await requestCts.CancelAsync();
        try
        {
            using var response = await request; // the outcome on the client side does not matter
        }
        catch (OperationCanceledException) { }

        Assert.Equal(
            RequestOutcome.Answered,
            await _factory.KamereonRequests[0].Outcome.WaitAsync(TimeSpan.FromSeconds(10), Ct)
        );
        var levels = JsonSerializer.Deserialize<JsonElement>(_factory.Renault.ReadState()).GetProperty("levels");
        Assert.Equal(20, levels.GetProperty("socMin").GetInt32());
        Assert.Equal(90, levels.GetProperty("socTarget").GetInt32());
    }

    private static StringContent Levels(int reserveLevel, int chargeLimit) =>
        Json($$"""{"reserveLevel":{{reserveLevel}},"chargeLimit":{{chargeLimit}}}""");

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private async Task<JsonElement> AssertValidationAsync(string body)
    {
        using var client = _factory.CreateClient();

        using var response = await client.PutAsync(LevelsUri, Json(body), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(ApiErrorCodes.Validation, problem.GetProperty("code").GetString());
        Assert.Empty(_factory.KamereonRequests);
        return problem;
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
