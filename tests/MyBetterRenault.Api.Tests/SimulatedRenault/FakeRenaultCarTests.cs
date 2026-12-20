using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.SimulatedRenault;

/// <summary>
/// The simulated Renault's car (tests/FakeRenault, ADR 0010): state, confirmation delays, queued
/// failures and the state file's knobs.
/// </summary>
public sealed class FakeRenaultCarTests : IAsyncDisposable
{
    private readonly FakeRenaultFactory _renault = new();
    private readonly HttpClient _client;

    public FakeRenaultCarTests()
    {
        // Starts the simulator, which deletes its state file: tests write theirs afterwards.
        _client = _renault.CreateClient();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _renault.DisposeAsync();
    }

    [Fact]
    public async Task Startup_deletes_the_state_file()
    {
        await using var renault = new FakeRenaultFactory();
        renault.WriteState("""{ "hvac": "on" }""");

        using var client = renault.CreateClient();

        Assert.False(File.Exists(renault.StateFile));
    }

    [Fact]
    public async Task Without_a_state_file_the_car_reports_hvac_off()
    {
        // Without a state file the default (realistic) latency applies; fine for two requests.
        var jwt = await FetchJwtAsync();

        using var response = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(response, HttpStatusCode.OK, "kamereon/hvac-status.off.json");
    }

    [Fact]
    public async Task Battery_status_serves_the_unplugged_capture_whatever_the_hvac_state()
    {
        _renault.WriteState("""{ "hvac": "on", "latencyMs": 0 }""");
        var jwt = await FetchJwtAsync();

        using var response = await _client.SendAsync(_renault.BatteryStatusRequest(jwt), Ct);

        await AssertFixtureAsync(response, HttpStatusCode.OK, "kamereon/battery-status.unplugged.json");
    }

    [Fact]
    public async Task The_charge_knob_patches_its_fields_over_the_unplugged_capture_and_reports_them_now()
    {
        _renault.WriteState(
            """{ "latencyMs": 0, "charge": { "plugStatus": 1, "chargingStatus": 1.0, "chargingRemainingTime": 85 } }"""
        );
        var jwt = await FetchJwtAsync();

        using var response = await _client.SendAsync(_renault.BatteryStatusRequest(jwt), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var attributes = await BatteryAttributesAsync(response);
        Assert.Equal(1, attributes.GetProperty("plugStatus").GetDouble());
        Assert.Equal(1.0, attributes.GetProperty("chargingStatus").GetDouble());
        Assert.Equal(85, attributes.GetProperty("chargingRemainingTime").GetDouble());
        Assert.Equal("2026-12-12T08:00:00Z", attributes.GetProperty("timestamp").GetString());
        Assert.Equal(
            "2026-12-12T08:00:00Z",
            attributes.GetProperty("chargingRemainingTimeLastUpdateDateTime").GetString()
        );
        Assert.Equal(85, attributes.GetProperty("batteryLevel").GetInt32());
    }

    [Fact]
    public async Task The_charge_report_time_is_kept_in_the_state_file_and_survives_later_reads()
    {
        _renault.WriteState(
            """{ "latencyMs": 0, "charge": { "plugStatus": 1, "chargingStatus": 1.0, "chargingRemainingTime": 85 } }"""
        );
        var jwt = await FetchJwtAsync();
        (await _client.SendAsync(_renault.BatteryStatusRequest(jwt), Ct)).Dispose();
        _renault.Time.Advance(TimeSpan.FromMinutes(5));

        using var response = await _client.SendAsync(_renault.BatteryStatusRequest(jwt), Ct);

        Assert.Equal(
            "2026-12-12T08:00:00Z",
            (await BatteryAttributesAsync(response)).GetProperty("timestamp").GetString()
        );
        using var state = JsonDocument.Parse(_renault.ReadState());
        Assert.Equal(
            new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero),
            state.RootElement.GetProperty("charge").GetProperty("reportedAt").GetDateTimeOffset()
        );
    }

    [Fact]
    public async Task The_charge_knob_serves_unmapped_codes_and_a_missing_remaining_time()
    {
        _renault.WriteState(
            """
            {
              "latencyMs": 0,
              "charge": {
                "plugStatus": 1,
                "chargingStatus": -1.4,
                "chargingRemainingTime": null,
                "reportedAt": "2026-12-12T07:30:00+00:00"
              }
            }
            """
        );
        var jwt = await FetchJwtAsync();

        using var response = await _client.SendAsync(_renault.BatteryStatusRequest(jwt), Ct);

        var attributes = await BatteryAttributesAsync(response);
        Assert.Equal(-1.4, attributes.GetProperty("chargingStatus").GetDouble());
        Assert.Equal(JsonValueKind.Null, attributes.GetProperty("chargingRemainingTime").ValueKind);
        Assert.Equal("2026-12-12T07:30:00Z", attributes.GetProperty("timestamp").GetString());
    }

    [Fact]
    public async Task Start_is_accepted_and_turns_hvac_on_after_the_confirmation_delay()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 15 }""");
        var jwt = await FetchJwtAsync();

        using var start = await _client.SendAsync(_renault.HvacStartRequest(jwt), Ct);
        using var before = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        _renault.Time.Advance(TimeSpan.FromSeconds(14));
        using var stillBefore = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        _renault.Time.Advance(TimeSpan.FromSeconds(1));
        using var after = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(start, HttpStatusCode.OK, "upstream/kamereon/hvac-start.start.json");
        await AssertFixtureAsync(before, HttpStatusCode.OK, "kamereon/hvac-status.off.json");
        await AssertFixtureAsync(stillBefore, HttpStatusCode.OK, "kamereon/hvac-status.off.json");
        await AssertStatusAsync(after, "kamereon/hvac-status.on.json", changedAt: _renault.Time.GetUtcNow());
    }

    [Fact]
    public async Task A_command_records_the_pending_change_in_the_state_file()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 15 }""");
        var jwt = await FetchJwtAsync();

        using var start = await _client.SendAsync(_renault.HvacStartRequest(jwt), Ct);

        using var state = JsonDocument.Parse(_renault.ReadState());
        var pending = state.RootElement.GetProperty("pending");
        Assert.Equal("on", pending.GetProperty("hvac").GetString());
        Assert.Equal(_renault.Time.GetUtcNow().AddSeconds(15), pending.GetProperty("at").GetDateTimeOffset());
    }

    [Fact]
    public async Task Stop_turns_hvac_off()
    {
        _renault.WriteState("""{ "hvac": "on", "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        var jwt = await FetchJwtAsync();

        using var stop = await _client.SendAsync(_renault.HvacStopRequest(jwt), Ct);
        using var status = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(stop, HttpStatusCode.OK, "upstream/kamereon/hvac-start.stop.json");
        await AssertStatusAsync(status, "kamereon/hvac-status.off.json", changedAt: _renault.Time.GetUtcNow());
    }

    // The captures' own timestamps are fixed (off's is older than on's), so without this a stop
    // could never confirm: the frontend needs lastUpdateTime to move past the one before the command.
    [Theory]
    [InlineData("off", "on")]
    [InlineData("on", "off")]
    public async Task A_confirmed_command_moves_the_reported_last_update_time_past_the_one_before(
        string from,
        string to
    )
    {
        _renault.WriteState($$"""{ "hvac": "{{from}}", "latencyMs": 0, "confirmAfterSeconds": 15 }""");
        var jwt = await FetchJwtAsync();
        using var before = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        var command = to == "on" ? _renault.HvacStartRequest(jwt) : _renault.HvacStopRequest(jwt);

        using var accepted = await _client.SendAsync(command, Ct);
        var takesEffectAt = _renault.Time.GetUtcNow().AddSeconds(15);
        _renault.Time.Advance(TimeSpan.FromSeconds(20));
        using var after = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(before, HttpStatusCode.OK, $"kamereon/hvac-status.{from}.json");
        await AssertStatusAsync(after, $"kamereon/hvac-status.{to}.json", changedAt: takesEffectAt);
        Assert.True(
            await LastUpdateTimeAsync(after) > await LastUpdateTimeAsync(before),
            "The confirmed command didn't move lastUpdateTime forward."
        );
    }

    [Fact]
    public async Task The_change_time_survives_later_reads()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        var jwt = await FetchJwtAsync();
        using var start = await _client.SendAsync(_renault.HvacStartRequest(jwt), Ct);
        var changedAt = _renault.Time.GetUtcNow();
        _renault.Time.Advance(TimeSpan.FromMinutes(5));

        using var status = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertStatusAsync(status, "kamereon/hvac-status.on.json", changedAt);
    }

    [Theory]
    [InlineData("on")]
    [InlineData("off")]
    public async Task Without_a_state_change_since_startup_the_capture_is_served_unchanged(string hvac)
    {
        _renault.WriteState($$"""{ "hvac": "{{hvac}}", "latencyMs": 0 }""");
        var jwt = await FetchJwtAsync();

        using var status = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(status, HttpStatusCode.OK, $"kamereon/hvac-status.{hvac}.json");
    }

    [Fact]
    public async Task A_car_that_ignores_commands_accepts_them_but_never_changes_state()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0, "confirmCommands": false }""");
        var jwt = await FetchJwtAsync();

        using var start = await _client.SendAsync(_renault.HvacStartRequest(jwt), Ct);
        using var status = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        await AssertFixtureAsync(status, HttpStatusCode.OK, "kamereon/hvac-status.off.json");
    }

    [Fact]
    public async Task New_levels_are_accepted_and_reported_with_their_time_after_the_confirmation_delay()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 15 }""");
        var jwt = await FetchJwtAsync();

        using var accepted = await _client.SendAsync(
            _renault.SetLevelsRequest(jwt, """{"socMin":20,"socTarget":90}"""),
            Ct
        );
        _renault.Time.Advance(TimeSpan.FromSeconds(14));
        using var before = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);
        _renault.Time.Advance(TimeSpan.FromSeconds(6));
        using var after = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);

        await AssertFixtureAsync(accepted, HttpStatusCode.OK, "upstream/kamereon/soc-levels.set.json");
        await AssertFixtureAsync(before, HttpStatusCode.OK, "kamereon/soc-levels.json");
        await AssertLevelsAsync(after, "2026-12-12T08:00:15Z", socMin: 20, socTarget: 90);
    }

    [Fact]
    public async Task Saving_unchanged_levels_leaves_their_timestamp_alone()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        var jwt = await FetchJwtAsync();

        // The capture's own values, then values set by a command.
        await SetLevelsAsync(jwt, """{"socMin":15,"socTarget":80}""");
        using var unchangedCapture = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);
        await SetLevelsAsync(jwt, """{"socMin":20,"socTarget":80}""");
        _renault.Time.Advance(TimeSpan.FromMinutes(5));
        await SetLevelsAsync(jwt, """{"socMin":20,"socTarget":80}""");
        using var unchangedCommand = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);

        await AssertFixtureAsync(unchangedCapture, HttpStatusCode.OK, "kamereon/soc-levels.json");
        await AssertLevelsAsync(unchangedCommand, "2026-12-12T08:00:00Z", socMin: 20, socTarget: 80);
    }

    [Fact]
    public async Task Pending_levels_and_a_pending_hvac_change_do_not_replace_each_other()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 15 }""");
        var jwt = await FetchJwtAsync();

        (await _client.SendAsync(_renault.HvacStartRequest(jwt), Ct)).Dispose();
        _renault.Time.Advance(TimeSpan.FromSeconds(5));
        await SetLevelsAsync(jwt, """{"socMin":20,"socTarget":90}""");
        _renault.Time.Advance(TimeSpan.FromSeconds(10));
        var hvacChangedAt = _renault.Time.GetUtcNow();
        using var hvac = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        using var levelsBefore = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);
        _renault.Time.Advance(TimeSpan.FromSeconds(5));
        using var levelsAfter = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);

        await AssertStatusAsync(hvac, "kamereon/hvac-status.on.json", hvacChangedAt);
        await AssertFixtureAsync(levelsBefore, HttpStatusCode.OK, "kamereon/soc-levels.json");
        await AssertLevelsAsync(levelsAfter, "2026-12-12T08:00:20Z", socMin: 20, socTarget: 90);
    }

    [Fact]
    public async Task A_car_that_ignores_commands_keeps_its_levels()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0, "confirmCommands": false }""");
        var jwt = await FetchJwtAsync();

        await SetLevelsAsync(jwt, """{"socMin":20,"socTarget":90}""");
        using var levels = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);

        await AssertFixtureAsync(levels, HttpStatusCode.OK, "kamereon/soc-levels.json");
    }

    [Fact]
    public async Task The_levels_knob_is_reported_as_is()
    {
        _renault.WriteState(
            """
            {
              "latencyMs": 0,
              "levels": {
                "socMin": 25,
                "socTarget": 70,
                "changedAt": "2026-12-12T07:30:00+00:00"
              }
            }
            """
        );
        var jwt = await FetchJwtAsync();

        using var levels = await _client.SendAsync(_renault.LevelsRequest(jwt), Ct);

        await AssertLevelsAsync(levels, "2026-12-12T07:30:00Z", socMin: 25, socTarget: 70);
    }

    [Fact]
    public async Task Each_request_takes_at_least_the_configured_latency()
    {
        _renault.WriteState("""{ "latencyMs": 500 }""");
        var elapsed = Stopwatch.StartNew();

        using var response = await _client.SendAsync(_renault.FetchJwtRequest(), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(500), $"Took {elapsed.Elapsed}.");
    }

    [Fact]
    public async Task Queued_kamereon_failures_answer_the_next_kamereon_requests_in_order_then_requests_succeed_again()
    {
        _renault.WriteState("""{ "latencyMs": 0 }""");
        var jwt = await FetchJwtAsync();
        _renault.WriteState(
            """
            {
              "latencyMs": 0,
              "failNext": [
                {
                  "service": "kamereon",
                  "status": 429,
                  "fixture": "upstream/kamereon/quota-limit.json"
                },
                {
                  "service": "kamereon",
                  "status": 401,
                  "fixture": "upstream/kamereon/unauthorized.json"
                }
              ]
            }
            """
        );

        using var first = await _client.SendAsync(_renault.BatteryStatusRequest(jwt), Ct);
        using var second = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        using var third = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(first, HttpStatusCode.TooManyRequests, "upstream/kamereon/quota-limit.json");
        await AssertFixtureAsync(second, HttpStatusCode.Unauthorized, "upstream/kamereon/unauthorized.json");
        await AssertFixtureAsync(third, HttpStatusCode.OK, "kamereon/hvac-status.off.json");
    }

    [Fact]
    public async Task A_queued_failure_waits_for_a_request_to_its_own_service()
    {
        _renault.WriteState(
            """
            {
              "latencyMs": 0,
              "failNext": [
                {
                  "service": "kamereon",
                  "status": 429,
                  "fixture": "upstream/kamereon/quota-limit.json"
                },
                {
                  "service": "gigya",
                  "status": 200,
                  "fixture": "upstream/gigya/get-jwt.403013.json"
                }
              ]
            }
            """
        );

        using var gigyaFailure = await _client.SendAsync(_renault.FetchJwtRequest(), Ct);
        var jwt = await FetchJwtAsync();
        using var kamereonFailure = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(gigyaFailure, HttpStatusCode.OK, "upstream/gigya/get-jwt.403013.json");
        await AssertFixtureAsync(kamereonFailure, HttpStatusCode.TooManyRequests, "upstream/kamereon/quota-limit.json");
    }

    [Fact]
    public async Task A_queued_failure_can_repeat_a_car_captures_own_status()
    {
        _renault.WriteState("""{ "latencyMs": 0 }""");
        var jwt = await FetchJwtAsync();
        _renault.WriteState(
            """
            {
              "latencyMs": 0,
              "hvac": "off",
              "failNext": [
                {
                  "service": "kamereon",
                  "fixture": "kamereon/hvac-status.on.json"
                }
              ]
            }
            """
        );

        using var response = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        await AssertFixtureAsync(response, HttpStatusCode.OK, "kamereon/hvac-status.on.json");
    }

    [Fact]
    public async Task A_rejected_request_neither_changes_state_nor_pops_a_queued_failure()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");
        var jwt = await FetchJwtAsync();
        _renault.WriteState(
            """
            {
              "latencyMs": 0,
              "confirmAfterSeconds": 0,
              "failNext": [
                {
                  "service": "kamereon",
                  "status": 429,
                  "fixture": "upstream/kamereon/quota-limit.json"
                }
              ]
            }
            """
        );

        using var rejected = await _client.SendAsync(
            _renault.HvacStartRequest(
                jwt,
                """{"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":30}}}"""
            ),
            Ct
        );
        using var failure = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        using var status = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        await AssertFixtureAsync(failure, HttpStatusCode.TooManyRequests, "upstream/kamereon/quota-limit.json");
        await AssertFixtureAsync(status, HttpStatusCode.OK, "kamereon/hvac-status.off.json");
    }

    [Theory]
    [InlineData("""{ "hvac": """, "invalid state file")]
    [InlineData("""{ "latencyMs": 0, "unknownKnob": true }""", "unknownKnob")]
    [InlineData("""{ "latencyMs": 0, "hvac": "warm" }""", "\"hvac\"")]
    [InlineData("""{ "latencyMs": -1 }""", "\"latencyMs\"")]
    [InlineData("""{ "latencyMs": 0, "confirmAfterSeconds": -1 }""", "\"confirmAfterSeconds\"")]
    [InlineData("""{ "latencyMs": 0, "jwtLifetimeSeconds": 0 }""", "\"jwtLifetimeSeconds\"")]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "failNext": [
            {
              "service": "car",
              "status": 401,
              "fixture": "upstream/kamereon/unauthorized.json"
            }
          ]
        }
        """,
        "service"
    )]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "failNext": [
            {
              "service": "kamereon",
              "fixture": "upstream/kamereon/unauthorized.json"
            }
          ]
        }
        """,
        "records no HTTP status"
    )]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "failNext": [
            {
              "service": "kamereon",
              "status": 500,
              "fixture": "kamereon/hvac-status.on.json"
            }
          ]
        }
        """,
        "captured with status 200"
    )]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "failNext": [
            {
              "service": "kamereon",
              "status": 99,
              "fixture": "upstream/kamereon/unauthorized.json"
            }
          ]
        }
        """,
        "HTTP status"
    )]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "failNext": [
            {
              "service": "kamereon",
              "status": 500,
              "fixture": "upstream/kamereon/missing.json"
            }
          ]
        }
        """,
        "does not exist"
    )]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "failNext": [
            {
              "service": "kamereon",
              "status": 500,
              "fixture": "../FakeRenault/fake-credentials.json"
            }
          ]
        }
        """,
        "relative to tests/fixtures"
    )]
    [InlineData("""{ "latencyMs": 0, "failNext": [{ "service": "kamereon", "status": 401 }] }""", "fixture")]
    [InlineData(
        """{ "latencyMs": 0, "charge": { "plugStatus": 1, "chargingStatus": 1.0 } }""",
        "chargingRemainingTime"
    )]
    [InlineData(
        """
        {
          "latencyMs": 0,
          "charge": {
            "plugStatus": 1,
            "chargingStatus": 1.0,
            "chargingRemainingTime": 85,
            "power": 7
          }
        }
        """,
        "power"
    )]
    [InlineData("""{ "latencyMs": 0, "levels": { "socMin": 20, "socTarget": 80 } }""", "changedAt")]
    public async Task An_invalid_state_file_fails_every_request_loudly(string state, string reason)
    {
        _renault.WriteState(state);

        using var response = await _client.SendAsync(_renault.FetchJwtRequest(), Ct);

        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(_renault.StateFile, body, StringComparison.Ordinal);
        Assert.Contains(reason, body, StringComparison.Ordinal);
    }

    private Task<string> FetchJwtAsync() => _renault.FetchJwtAsync(_client, Ct);

    /// <summary>The capture, byte for byte, except <c>lastUpdateTime</c> = <paramref name="changedAt"/> in the capture's format.</summary>
    private static async Task AssertStatusAsync(HttpResponseMessage response, string fixture, DateTimeOffset changedAt)
    {
        var timestamp = changedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var expected = Regex.Replace(
            Fixtures.Read(fixture),
            "(\"lastUpdateTime\": \")[^\"]*(\")",
            $"${{1}}{timestamp}${{2}}"
        );
        Assert.NotEqual(Fixtures.Read(fixture), expected);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task SetLevelsAsync(string jwt, string body)
    {
        using var response = await _client.SendAsync(_renault.SetLevelsRequest(jwt, body), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task AssertLevelsAsync(
        HttpResponseMessage response,
        string timestamp,
        int socMin,
        int socTarget
    )
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(
            $$"""{"lastEnergyUpdateTimestamp":"{{timestamp}}","socMin":{{socMin}},"socTarget":{{socTarget}}}""",
            await response.Content.ReadAsStringAsync(Ct)
        );
    }

    private static async Task<JsonElement> BatteryAttributesAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return body.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }

    private static async Task<DateTimeOffset> LastUpdateTimeAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return body
            .RootElement.GetProperty("data")
            .GetProperty("attributes")
            .GetProperty("lastUpdateTime")
            .GetDateTimeOffset();
    }

    private static async Task AssertFixtureAsync(HttpResponseMessage response, HttpStatusCode status, string fixture)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(Fixtures.Read(fixture), await response.Content.ReadAsStringAsync(Ct));
    }
}
