using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// The native Kamereon client (ADR 0009): requests on the wire, strict reading, the 401 retry, the
/// command queue, the operation timeout, cancellation and the log lines. The JWT is faked; GigyaJwtProviderTests
/// cover it.
/// </summary>
public sealed class HttpRenaultClientTests : IDisposable
{
    private const string Base =
        "https://kamereon.example.test/commerce/v1/accounts/ACCOUNT_ID/kamereon/kca/car-adapter";
    private const string LevelsUrl =
        "https://kamereon.example.test/commerce/v1/accounts/ACCOUNT_ID/kamereon/kcm/v1/vehicles/VF1AAAAA000000000/ev/soc-levels?country=FR";
    private const string StartBody =
        """{"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":21}}}""";
    private const string StopBody = """{"data":{"type":"HvacStart","attributes":{"action":"stop"}}}""";

    private readonly TestCredentialFile _file = new();
    private readonly StubHttpHandler _kamereon = new();
    private readonly FakeJwtSource _jwt = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<HttpRenaultClient> _logger = new();
    private HttpRenaultClient _client;

    public HttpRenaultClientTests()
    {
        _client = CreateClient(RenaultLimits.Default);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Real time: a call the fake clock fails to time out should fail the test, not hang it.
    private static TimeSpan Guard => TimeSpan.FromSeconds(10);

    public void Dispose()
    {
        _client.Dispose();
        _file.Dispose();
    }

    // Requests

    [Fact]
    public async Task Hvac_status_gets_the_v1_hvac_status_endpoint()
    {
        _kamereon.RespondFixture("kamereon/hvac-status.on.json");

        await _client.GetHvacStatusAsync(Ct);

        var request = Assert.Single(_kamereon.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"{Base}/v1/cars/VF1AAAAA000000000/hvac-status?country=FR", request.Uri.ToString());
        AssertKamereonHeaders(request, FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task Battery_status_gets_the_v2_battery_status_endpoint()
    {
        _kamereon.RespondFixture("kamereon/battery-status.unplugged.json");

        await _client.GetBatteryStatusAsync(Ct);

        var request = Assert.Single(_kamereon.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"{Base}/v2/cars/VF1AAAAA000000000/battery-status?country=FR", request.Uri.ToString());
        AssertKamereonHeaders(request, FakeJwtSource.Jwt(1));
    }

    [Theory]
    [InlineData(18)]
    [InlineData(21)]
    [InlineData(25)]
    public async Task Start_posts_hvac_start_with_an_integer_temperature(int temperature)
    {
        _kamereon.Respond(200, "{}");

        await _client.StartHvacAsync(temperature);

        var request = Assert.Single(_kamereon.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"{Base}/v1/cars/VF1AAAAA000000000/actions/hvac-start?country=FR", request.Uri.ToString());
        Assert.Equal(
            StartBody.Replace(
                "21",
                temperature.ToString(System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.Ordinal
            ),
            request.Body
        );
        AssertKamereonHeaders(request, FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task Stop_posts_the_stop_action_to_the_hvac_start_endpoint()
    {
        _kamereon.Respond(200, "{}");

        await _client.StopHvacAsync();

        var request = Assert.Single(_kamereon.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"{Base}/v1/cars/VF1AAAAA000000000/actions/hvac-start?country=FR", request.Uri.ToString());
        JsonAssert.Equal(StopBody, request.Body);
        AssertKamereonHeaders(request, FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task Battery_levels_gets_the_kcm_soc_levels_endpoint()
    {
        _kamereon.RespondFixture("kamereon/soc-levels.json");

        var levels = await _client.GetBatteryLevelsAsync(Ct);

        Assert.Equal(
            new KamereonSocLevelsResponse(new(2026, 12, 7, 20, 31, 44, TimeSpan.Zero), SocMin: 15, SocTarget: 80),
            levels
        );
        var request = Assert.Single(_kamereon.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(LevelsUrl, request.Uri.ToString());
        AssertKamereonHeaders(request, FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task Setting_battery_levels_posts_both_to_the_same_endpoint_without_an_envelope()
    {
        _kamereon.RespondFixture("upstream/kamereon/soc-levels.set.json", 200);

        await _client.SetBatteryLevelsAsync(reserveLevel: 20, chargeLimit: 85);

        var request = Assert.Single(_kamereon.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(LevelsUrl, request.Uri.ToString());
        Assert.Equal("""{"socMin":20,"socTarget":85}""", request.Body);
        AssertKamereonHeaders(request, FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task Hvac_status_returns_the_attributes()
    {
        _kamereon.RespondFixture("kamereon/hvac-status.on.json");

        var attributes = await _client.GetHvacStatusAsync(Ct);

        Assert.Equal(15.0, attributes.SocThreshold);
    }

    [Fact]
    public async Task Battery_status_returns_the_attributes()
    {
        _kamereon.RespondFixture("kamereon/battery-status.unplugged.json");

        var attributes = await _client.GetBatteryStatusAsync(Ct);

        Assert.Equal(85, attributes.BatteryLevel);
    }

    // Strict reading

    [Fact]
    public async Task Status_accepts_fields_the_app_does_not_read()
    {
        _kamereon.Respond(
            200,
            Envelope(
                """
                {
                  "internalTemperature": -5.0,
                  "hvacStatus": "on",
                  "socThreshold": 15.0,
                  "lastUpdateTime": "2026-12-01T06:24:22Z",
                  "newField": [
                    1,
                    2
                  ]
                }
                """
            )
        );

        var attributes = await _client.GetHvacStatusAsync(Ct);

        Assert.Equal(-5.0, attributes.InternalTemperature);
    }

    [Theory]
    [InlineData(
        """, "plugStatus": null, "chargingStatus": null, "chargingRemainingTime": null, "chargingRemainingTimeLastUpdateDateTime": null"""
    )]
    [InlineData("")]
    public async Task Battery_status_reads_missing_or_null_charge_fields(string chargeMembers)
    {
        // The mapping turns them into an unknown charge state; the battery values must survive.
        _kamereon.Respond(
            200,
            Envelope(
                $$"""
                {
                  "timestamp": "2026-11-30T14:42:22Z",
                  "batteryLevel": 85,
                  "batteryAutonomy": 241{{chargeMembers}}
                }
                """
            )
        );

        var attributes = await _client.GetBatteryStatusAsync(Ct);

        Assert.Equal(85, attributes.BatteryLevel);
    }

    public static TheoryData<string, string> BodiesThatBreakTheContract =>
        new()
        {
            // The envelope
            { "hvac-status", "" },
            { "hvac-status", "not json" },
            { "hvac-status", "null" },
            { "hvac-status", "{}" },
            { "hvac-status", """{"data": null}""" },
            { "hvac-status", """{"data": {}}""" },
            { "hvac-status", """{"data": {"attributes": null}}""" },
            { "battery-status", "not json" },
            { "battery-status", """{"data": {"attributes": null}}""" },
            // A field the app reads is missing, null or of the wrong type
            {
                "hvac-status",
                Envelope(
                    """{"internalTemperature": -5.0, "hvacStatus": "on", "lastUpdateTime": "2026-12-01T06:24:22Z"}"""
                )
            },
            {
                "hvac-status",
                Envelope(
                    """
                    {
                      "internalTemperature": null,
                      "hvacStatus": "on",
                      "socThreshold": 15.0,
                      "lastUpdateTime": "2026-12-01T06:24:22Z"
                    }
                    """
                )
            },
            { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": "on", "socThreshold": 15.0}""") },
            {
                "hvac-status",
                Envelope(
                    """
                    {
                      "internalTemperature": "cold",
                      "hvacStatus": "on",
                      "socThreshold": 15.0,
                      "lastUpdateTime": "2026-12-01T06:24:22Z"
                    }
                    """
                )
            },
            { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryAutonomy": 241}""") },
            {
                "battery-status",
                Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": null}""")
            },
            { "battery-status", Envelope("""{"timestamp": 1, "batteryLevel": 85, "batteryAutonomy": 241}""") },
            {
                "battery-status",
                Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": "full", "batteryAutonomy": 241}""")
            },
            // A charge field may be missing or null, but not of another type
            {
                "battery-status",
                Envelope(
                    """
                    {
                      "timestamp": "2026-11-30T14:42:22Z",
                      "batteryLevel": 85,
                      "batteryAutonomy": 241,
                      "plugStatus": "plugged"
                    }
                    """
                )
            },
            {
                "battery-status",
                Envelope(
                    """
                    {
                      "timestamp": "2026-11-30T14:42:22Z",
                      "batteryLevel": 85,
                      "batteryAutonomy": 241,
                      "chargingStatus": "1.0"
                    }
                    """
                )
            },
            {
                "battery-status",
                Envelope(
                    """
                    {
                      "timestamp": "2026-11-30T14:42:22Z",
                      "batteryLevel": 85,
                      "batteryAutonomy": 241,
                      "chargingRemainingTime": "85"
                    }
                    """
                )
            },
            {
                "battery-status",
                Envelope(
                    """
                    {
                      "timestamp": "2026-11-30T14:42:22Z",
                      "batteryLevel": 85,
                      "batteryAutonomy": 241,
                      "chargingRemainingTimeLastUpdateDateTime": 5
                    }
                    """
                )
            },
            // The levels: a flat object, every field required
            { "soc-levels", "" },
            { "soc-levels", "not json" },
            { "soc-levels", "null" },
            { "soc-levels", "[]" },
            { "soc-levels", "15" },
            { "soc-levels", "{}" },
            {
                "soc-levels",
                Envelope("""{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": 15, "socTarget": 80}""")
            },
            { "soc-levels", """{"socMin": 15, "socTarget": 80}""" },
            { "soc-levels", """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socTarget": 80}""" },
            {
                "soc-levels",
                """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": 15, "socTarget": null}"""
            },
            {
                "soc-levels",
                """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": "15", "socTarget": 80}"""
            },
            { "soc-levels", """{"lastEnergyUpdateTimestamp": 1, "socMin": 15, "socTarget": 80}""" },
            // hvacStatus is "on" or "off", nothing else
            {
                "hvac-status",
                Envelope(
                    """
                    {
                      "internalTemperature": -5.0,
                      "hvacStatus": "pending",
                      "socThreshold": 15.0,
                      "lastUpdateTime": "2026-12-01T06:24:22Z"
                    }
                    """
                )
            },
            {
                "hvac-status",
                Envelope(
                    """
                    {
                      "internalTemperature": -5.0,
                      "hvacStatus": "",
                      "socThreshold": 15.0,
                      "lastUpdateTime": "2026-12-01T06:24:22Z"
                    }
                    """
                )
            },
            {
                "hvac-status",
                Envelope(
                    """
                    {
                      "internalTemperature": -5.0,
                      "hvacStatus": 1,
                      "socThreshold": 15.0,
                      "lastUpdateTime": "2026-12-01T06:24:22Z"
                    }
                    """
                )
            },
            {
                "hvac-status",
                Envelope(
                    """
                    {
                      "internalTemperature": -5.0,
                      "hvacStatus": "1",
                      "socThreshold": 15.0,
                      "lastUpdateTime": "2026-12-01T06:24:22Z"
                    }
                    """
                )
            },
        };

    [Theory]
    [MemberData(nameof(BodiesThatBreakTheContract))]
    public async Task A_status_body_that_breaks_the_contract_is_unexpected_response(string operation, string body)
    {
        _kamereon.Respond(200, body);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        Assert.Equal(ApiErrorCodes.UnexpectedResponse, exception.Code);
    }

    [Theory]
    [InlineData(200, "")]
    [InlineData(200, "not json")]
    [InlineData(202, """{"unexpected": true}""")]
    public async Task A_command_success_body_is_ignored(int status, string body)
    {
        _kamereon.Respond(status, body);
        _kamereon.Respond(status, body);
        _kamereon.Respond(status, body);

        await _client.StartHvacAsync(21);
        await _client.StopHvacAsync();
        await _client.SetBatteryLevelsAsync(20, 80);

        Assert.DoesNotContain(Logs(), record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task A_credential_problem_fails_before_any_request()
    {
        File.Delete(_file.Path);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
        Assert.Empty(_kamereon.Requests);
    }

    [Fact]
    public async Task A_jwt_failure_keeps_its_code()
    {
        _jwt.OnGet = (_, _) => throw new RenaultException(ApiErrorCodes.AuthRequired, "rejected");

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _client.StartHvacAsync(21));

        Assert.Equal(ApiErrorCodes.AuthRequired, exception.Code);
        Assert.Empty(_kamereon.Requests);
    }

    // The 401 retry

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("battery-status")]
    [InlineData("hvac-start")]
    [InlineData("hvac-stop")]
    [InlineData("soc-levels")]
    [InlineData("soc-levels-set")]
    public async Task Unauthorized_invalidates_the_rejected_jwt_and_retries_once_with_a_fresh_one(string operation)
    {
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        RespondSuccess(operation);

        await RunAsync(operation);

        Assert.Equal([FakeJwtSource.Jwt(1)], _jwt.Invalidated);
        Assert.Equal(2, _kamereon.Requests.Count);
        Assert.Equal(FakeJwtSource.Jwt(1), _kamereon.Requests[0].Headers["x-gigya-id_token"]);
        Assert.Equal(FakeJwtSource.Jwt(2), _kamereon.Requests[1].Headers["x-gigya-id_token"]);
        Assert.Equal(_kamereon.Requests[0].Body, _kamereon.Requests[1].Body);
    }

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("hvac-start")]
    public async Task Unauthorized_again_with_a_fresh_jwt_is_upstream_error(string operation)
    {
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
        Assert.Equal(2, _kamereon.Requests.Count);
    }

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("hvac-start")]
    [InlineData("hvac-stop")]
    public async Task Overloaded_is_rate_limited_without_a_retry(string operation)
    {
        _kamereon.RespondFixture("upstream/kamereon/quota-limit.json", 429);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        Assert.Equal(ApiErrorCodes.RateLimited, exception.Code);
        Assert.Single(_kamereon.Requests);
        Assert.Empty(_jwt.Invalidated);
    }

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("hvac-start")]
    [InlineData("hvac-stop")]
    [InlineData("soc-levels-set")]
    public async Task Another_failure_is_upstream_error_without_a_retry(string operation)
    {
        _kamereon.Respond(502, "<html><body>Bad Gateway</body></html>");

        var exception = await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
        Assert.Single(_kamereon.Requests);
    }

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("hvac-start")]
    [InlineData("hvac-stop")]
    [InlineData("soc-levels-set")]
    public async Task A_network_failure_is_upstream_error_without_a_retry(string operation)
    {
        // For a command it may have reached the car, so it is never sent twice.
        _kamereon.Throw(new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely."));

        var exception = await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
        Assert.Single(_kamereon.Requests);
    }

    // Cancellation

    [Fact]
    public async Task A_status_read_cancels_with_the_callers_token()
    {
        var started = new TaskCompletionSource();
        _kamereon.Hang(started);
        using var caller = new CancellationTokenSource();

        var read = _client.GetHvacStatusAsync(caller.Token);
        await started.Task.WaitAsync(Guard, Ct);
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
    }

    // Commands take no token (IRenaultClient): nothing but the operation timeout can cancel them.

    // The command queue

    [Fact]
    public async Task A_command_waiting_too_long_in_the_queue_is_busy()
    {
        _client.Dispose();
        _client = CreateClient(RenaultLimits.Default with { CommandQueueTimeout = TimeSpan.FromMilliseconds(50) });
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _kamereon.RespondAfter(release.Task, started, 200, "{}");

        var first = _client.StartHvacAsync(21);
        await started.Task.WaitAsync(Guard, Ct);
        var exception = await Assert.ThrowsAsync<RenaultException>(() => _client.StopHvacAsync());
        release.SetResult();
        await first;

        Assert.Equal(ApiErrorCodes.Busy, exception.Code);
        Assert.Single(_kamereon.Requests);
    }

    [Fact]
    public async Task A_command_runs_once_the_previous_one_finishes()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _kamereon.RespondAfter(release.Task, started, 200, "{}");
        _kamereon.Respond(200, "{}");

        var start = _client.StartHvacAsync(21);
        await started.Task.WaitAsync(Guard, Ct);
        var stop = _client.StopHvacAsync();
        Assert.Single(_kamereon.Requests);
        release.SetResult();
        await Task.WhenAll(start, stop);

        Assert.Equal(2, _kamereon.Requests.Count);
        JsonAssert.Equal(StopBody, _kamereon.Requests[1].Body);
    }

    [Fact]
    public async Task Setting_battery_levels_waits_in_the_same_queue_as_hvac_commands()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _kamereon.RespondAfter(release.Task, started, 200, "{}");
        _kamereon.Respond(200, "{}");

        var start = _client.StartHvacAsync(21);
        await started.Task.WaitAsync(Guard, Ct);
        var setLevels = _client.SetBatteryLevelsAsync(20, 80);
        Assert.Single(_kamereon.Requests);
        release.SetResult();
        await Task.WhenAll(start, setLevels);

        Assert.Equal(2, _kamereon.Requests.Count);
    }

    [Fact]
    public async Task Status_reads_do_not_wait_for_a_command()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _kamereon.RespondAfter(release.Task, started, 200, "{}");
        _kamereon.RespondFixture("kamereon/hvac-status.on.json");

        var command = _client.StartHvacAsync(21);
        await started.Task.WaitAsync(Guard, Ct);
        await _client.GetHvacStatusAsync(Ct);
        release.SetResult();
        await command;
    }

    [Fact]
    public async Task Two_status_reads_are_in_flight_at_once()
    {
        var release = new TaskCompletionSource();
        var hvacStarted = new TaskCompletionSource();
        var batteryStarted = new TaskCompletionSource();
        async Task<HttpResponseMessage> HoldUntilReleased(RecordedRequest request, CancellationToken cancellationToken)
        {
            var isHvac = request.Uri.AbsolutePath.EndsWith("/hvac-status", StringComparison.Ordinal);
            (isHvac ? hvacStarted : batteryStarted).TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
            var fixture = isHvac ? "kamereon/hvac-status.on.json" : "kamereon/battery-status.unplugged.json";
            return StubHttpHandler.Response(200, Fixtures.Response(fixture).Body);
        }

        _kamereon.Respond(HoldUntilReleased);
        _kamereon.Respond(HoldUntilReleased);

        var hvac = _client.GetHvacStatusAsync(Ct);
        var battery = _client.GetBatteryStatusAsync(Ct);

        // Both requests arrive before either is answered.
        await Task.WhenAll(hvacStarted.Task, batteryStarted.Task).WaitAsync(Guard, Ct);
        release.SetResult();
        await Task.WhenAll(hvac, battery);
    }

    // The operation timeout

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("hvac-start")]
    public async Task A_request_that_outlasts_the_operation_timeout_is_upstream_timeout(string operation)
    {
        var started = new TaskCompletionSource();
        _kamereon.Hang(started);

        var call = RunAsync(operation);
        await started.Task.WaitAsync(Guard, Ct);
        _time.Advance(RenaultLimits.Default.OperationTimeout);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => call.WaitAsync(Guard, Ct));
        Assert.Equal(ApiErrorCodes.UpstreamTimeout, exception.Code);
    }

    [Fact]
    public async Task One_operation_timeout_covers_the_jwt_fetch_the_request_and_the_retry()
    {
        // 20 s fetching the JWT, an instant 401, then a retry that hangs: no step reaches 30 s on its own.
        var fetchStarted = new TaskCompletionSource();
        var fetchRelease = new TaskCompletionSource();
        _jwt.OnGet = async (call, cancellationToken) =>
        {
            if (call == 1)
            {
                fetchStarted.SetResult();
                await fetchRelease.Task.WaitAsync(cancellationToken);
            }
        };
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        var retryStarted = new TaskCompletionSource();
        _kamereon.Hang(retryStarted);

        var call = _client.StartHvacAsync(21);
        await fetchStarted.Task.WaitAsync(Guard, Ct);
        _time.Advance(TimeSpan.FromSeconds(20));
        fetchRelease.SetResult();
        await retryStarted.Task.WaitAsync(Guard, Ct);
        _time.Advance(TimeSpan.FromSeconds(10));

        var exception = await Assert.ThrowsAsync<RenaultException>(() => call.WaitAsync(Guard, Ct));
        Assert.Equal(ApiErrorCodes.UpstreamTimeout, exception.Code);
        Assert.Equal(2, _kamereon.Requests.Count);
    }

    [Fact]
    public async Task A_jwt_fetch_that_outlasts_the_operation_timeout_is_upstream_timeout()
    {
        var fetchStarted = new TaskCompletionSource();
        _jwt.OnGet = async (_, cancellationToken) =>
        {
            fetchStarted.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        };

        var call = _client.GetHvacStatusAsync(Ct);
        await fetchStarted.Task.WaitAsync(Guard, Ct);
        _time.Advance(RenaultLimits.Default.OperationTimeout);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => call.WaitAsync(Guard, Ct));
        Assert.Equal(ApiErrorCodes.UpstreamTimeout, exception.Code);
        Assert.Empty(_kamereon.Requests);
    }

    // Logging

    [Fact]
    public async Task A_status_read_logs_one_line_with_the_redacted_response_body_and_no_request_body()
    {
        _kamereon.RespondFixture("kamereon/hvac-status.on.json");

        await _client.GetHvacStatusAsync(Ct);

        var entry = Assert.Single(Logs());
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("hvac-status", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("1", entry.GetStructuredStateValue("Attempts"));
        Assert.Equal("200", entry.GetStructuredStateValue("HttpStatus"));
        Assert.Null(entry.GetStructuredStateValue("RenaultErrorCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        Assert.Null(entry.GetStructuredStateValue("RequestBody"));
        Assert.Equal(
            Fixtures
                .Response("kamereon/hvac-status.on.json")
                .Body.Replace("VF1AAAAA000000000", "[VIN]", StringComparison.Ordinal),
            entry.GetStructuredStateValue("Response")
        );
        Assert.NotNull(entry.GetStructuredStateValue("ElapsedMs"));
        Assert.NotNull(entry.GetStructuredStateValue("JwtMs"));
        Assert.NotNull(entry.GetStructuredStateValue("KamereonMs"));
    }

    [Fact]
    public async Task A_status_read_logs_fields_the_app_does_not_read_exactly_as_received()
    {
        const string Attributes = """
            {
              "internalTemperature": -5.0,
              "hvacStatus": "on",
              "socThreshold": 15.0,
              "lastUpdateTime": "2026-12-01T06:24:22+00:00",
              "newField": [
                1,
                2
              ]
            }
            """;
        _kamereon.Respond(200, Envelope(Attributes));

        await _client.GetHvacStatusAsync(Ct);

        Assert.Contains(
            Attributes,
            Assert.Single(Logs()).GetStructuredStateValue("Response"),
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(
        "hvac-status",
        """
        {
          "data": {
            "id": "VF1AAAAA000000000",
            "attributes": {
              "internalTemperature": -5.0,
              "hvacStatus": "on",
              "lastUpdateTime": "2026-12-01T06:24:22Z"
            }
          }
        }
        """,
        "socThreshold"
    )]
    [InlineData(
        "soc-levels",
        """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socTarget": 80, "vin": "VF1AAAAA000000000"}""",
        "socMin"
    )]
    public async Task A_body_that_breaks_the_contract_logs_one_warning_with_the_reason_and_the_redacted_body(
        string operation,
        string body,
        string missingField
    )
    {
        _kamereon.Respond(200, body);

        await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        var entry = Assert.Single(Logs());
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(operation, entry.GetStructuredStateValue("Operation"));
        Assert.Equal(ApiErrorCodes.UnexpectedResponse, entry.GetStructuredStateValue("ErrorCode"));
        Assert.Equal(
            body.Replace("VF1AAAAA000000000", "[VIN]", StringComparison.Ordinal),
            entry.GetStructuredStateValue("Response")
        );
        Assert.Contains(missingField, entry.GetStructuredStateValue("Reason"), StringComparison.Ordinal);
        LogAssert.ContainsNoSecrets(Logs(), FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task A_long_body_that_is_not_json_is_logged_redacted_and_truncated()
    {
        _kamereon.Respond(200, "VF1AAAAA000000000 " + new string('x', 3000));

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        var entry = Assert.Single(Logs());
        var response = entry.GetStructuredStateValue("Response")!;
        Assert.Equal(2049, response.Length); // 2 KB + "…"
        Assert.StartsWith("[VIN] xxx", response, StringComparison.Ordinal);
        LogAssert.ContainsNoSecrets(Logs(), FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task A_command_logs_one_line_with_its_request_body_and_the_redacted_response_body()
    {
        _kamereon.Respond(
            200,
            """{"data":{"type":"HvacStart","id":"VF1AAAAA000000000","attributes":{"action":"start"}}}"""
        );

        await _client.StartHvacAsync(21);

        var entry = Assert.Single(Logs());
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("hvac-start", entry.GetStructuredStateValue("Operation"));
        Assert.Equal(StartBody, entry.GetStructuredStateValue("RequestBody"));
        Assert.Equal(
            """{"data":{"type":"HvacStart","id":"[VIN]","attributes":{"action":"start"}}}""",
            entry.GetStructuredStateValue("Response")
        );
    }

    [Fact]
    public async Task Stop_logs_its_request_body()
    {
        _kamereon.Respond(200, "{}");

        await _client.StopHvacAsync();

        var entry = Assert.Single(Logs());
        Assert.Equal("hvac-stop", entry.GetStructuredStateValue("Operation"));
        Assert.Equal(StopBody, entry.GetStructuredStateValue("RequestBody"));
    }

    [Fact]
    public async Task Setting_battery_levels_logs_its_request_and_response_bodies()
    {
        _kamereon.Respond(200, """{"commandId":"commandId-1234","vin":"VF1AAAAA000000000"}""");

        await _client.SetBatteryLevelsAsync(20, 80);

        var entry = Assert.Single(Logs());
        Assert.Equal("soc-levels-set", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("""{"socMin":20,"socTarget":80}""", entry.GetStructuredStateValue("RequestBody"));
        Assert.Equal("""{"commandId":"commandId-1234","vin":"[VIN]"}""", entry.GetStructuredStateValue("Response"));
    }

    [Fact]
    public async Task A_retried_operation_logs_two_attempts_and_a_separate_warning_for_the_rejection()
    {
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        _kamereon.RespondFixture("kamereon/hvac-status.on.json");

        await _client.GetHvacStatusAsync(Ct);

        var entry = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Equal("2", entry.GetStructuredStateValue("Attempts"));
        Assert.Equal("200", entry.GetStructuredStateValue("HttpStatus"));
        var warning = Assert.Single(Logs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("401", warning.GetStructuredStateValue("HttpStatus"));
        Assert.Equal("err.func.wired.unauthorized", warning.GetStructuredStateValue("RenaultErrorCode"));
        Assert.Contains(
            "err.func.wired.unauthorized",
            warning.GetStructuredStateValue("Body"),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task A_retry_that_is_rejected_again_logs_the_second_rejection_on_the_operation_line_only()
    {
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        Assert.Equal(2, Logs().Count);
        var entry = Assert.Single(Logs(), record => record.GetStructuredStateValue("Attempts") == "2");
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(
            "err.func.wired.unauthorized",
            entry.GetStructuredStateValue("Response"),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task A_failure_logs_one_warning_with_the_codes_and_the_redacted_truncated_body()
    {
        _kamereon.Respond(
            500,
            $$"""
            {
              "errors": [
                {
                  "errorCode": "err.tech.500",
                  "errorMessage": "car VF1AAAAA000000000 {{new string('x', 3000)}}"
                }
              ]
            }
            """
        );

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        var entry = Assert.Single(Logs());
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("500", entry.GetStructuredStateValue("HttpStatus"));
        Assert.Equal("err.tech.500", entry.GetStructuredStateValue("RenaultErrorCode"));
        Assert.Equal(ApiErrorCodes.UpstreamError, entry.GetStructuredStateValue("ErrorCode"));
        var body = entry.GetStructuredStateValue("Response")!;
        Assert.Equal(2049, body.Length); // 2 KB + "…"
        Assert.Contains("car [VIN] xxx", body, StringComparison.Ordinal);
        LogAssert.ContainsNoSecrets(Logs(), FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task A_connection_failure_logs_one_warning_with_the_cause()
    {
        _kamereon.Throw(
            new HttpRequestException(HttpRequestError.NameResolutionError, "No such host (kamereon.example.test:443)")
        );

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        var entry = Assert.Single(Logs());
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(ApiErrorCodes.UpstreamError, entry.GetStructuredStateValue("ErrorCode"));
        Assert.Contains("NameResolutionError", entry.GetStructuredStateValue("Reason"), StringComparison.Ordinal);
        LogAssert.ContainsNoSecrets(Logs(), FakeJwtSource.Jwt(1));
    }

    [Fact]
    public async Task Busy_is_logged_on_the_operation_line()
    {
        _client.Dispose();
        _client = CreateClient(RenaultLimits.Default with { CommandQueueTimeout = TimeSpan.FromMilliseconds(50) });
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _kamereon.RespondAfter(release.Task, started, 200, "{}");

        var first = _client.StartHvacAsync(21);
        await started.Task.WaitAsync(Guard, Ct);
        await Assert.ThrowsAsync<RenaultException>(() => _client.StopHvacAsync());
        release.SetResult();
        await first;

        var stop = Assert.Single(Logs(), record => record.GetStructuredStateValue("Operation") == "hvac-stop");
        Assert.Equal(LogLevel.Warning, stop.Level);
        Assert.Equal(ApiErrorCodes.Busy, stop.GetStructuredStateValue("ErrorCode"));
        Assert.Equal("0", stop.GetStructuredStateValue("Attempts"));
    }

    [Fact]
    public async Task Never_logs_the_url_headers_or_credentials()
    {
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        _kamereon.Respond(200, "{}");
        _kamereon.Throw(
            new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused (kamereon.example.test:443)")
        );

        await _client.StartHvacAsync(21);
        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        LogAssert.ContainsNoSecrets(Logs(), FakeJwtSource.Jwt(1), FakeJwtSource.Jwt(2));
    }

    /// <summary>The Kamereon envelope around the given attributes, shaped like the real captures.</summary>
    private static string Envelope(string attributes) =>
        """{"data": {"id": "VF1AAAAA000000000", "attributes": """ + attributes + "}}";

    private HttpRenaultClient CreateClient(RenaultLimits limits) =>
        new(
            new StubHttpClientFactory(
                new Dictionary<string, HttpMessageHandler> { [HttpRenaultClient.HttpClientName] = _kamereon }
            ),
            new CredentialFile(_file.Path),
            _jwt,
            limits,
            _time,
            _logger
        );

    private static void AssertKamereonHeaders(RecordedRequest request, string jwt)
    {
        Assert.Equal("application/vnd.api+json", request.Headers["Content-Type"]);
        Assert.Equal(TestCredentialFile.KamereonApiKey, request.Headers["apikey"]);
        Assert.Equal(jwt, request.Headers["x-gigya-id_token"]);
    }

    private void RespondSuccess(string operation)
    {
        switch (operation)
        {
            case "hvac-status":
                _kamereon.RespondFixture("kamereon/hvac-status.on.json");
                break;
            case "battery-status":
                _kamereon.RespondFixture("kamereon/battery-status.unplugged.json");
                break;
            case "soc-levels":
                _kamereon.RespondFixture("kamereon/soc-levels.json");
                break;
            default:
                _kamereon.Respond(200, "{}");
                break;
        }
    }

    private Task RunAsync(string operation) =>
        operation switch
        {
            "hvac-status" => _client.GetHvacStatusAsync(Ct),
            "battery-status" => _client.GetBatteryStatusAsync(Ct),
            "hvac-start" => _client.StartHvacAsync(21),
            "hvac-stop" => _client.StopHvacAsync(),
            "soc-levels" => _client.GetBatteryLevelsAsync(Ct),
            "soc-levels-set" => _client.SetBatteryLevelsAsync(20, 80),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

    private IReadOnlyList<FakeLogRecord> Logs() => _logger.Collector.GetSnapshot();
}
