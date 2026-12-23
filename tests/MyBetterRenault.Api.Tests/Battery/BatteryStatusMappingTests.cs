using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Features.Battery;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Battery;

/// <summary>
/// The charge codes come from renault-api's <c>ChargeState</c> and <c>PlugState</c> enums
/// (v0.6.4-7-ga143645, <c>kamereon/enums.py</c>); which are captured from our car is in
/// docs/renault-contract.md#charge-state.
/// </summary>
public sealed class BatteryStatusMappingTests
{
    private static readonly DateTimeOffset Timestamp = new(2026, 11, 30, 14, 42, 22, TimeSpan.Zero);

    private readonly FakeLogger<BatteryStatusMapping> _logger = new();
    private readonly BatteryStatusMapping _mapping;

    public BatteryStatusMappingTests() => _mapping = new BatteryStatusMapping(_logger);

    private BatteryStatusResponse MapFixture(string name)
    {
        var envelope = JsonSerializer.Deserialize<KamereonResponse<BatteryStatusAttributes>>(
            Fixtures.Read(name),
            KamereonJson.Options
        );
        Assert.NotNull(envelope);
        return _mapping.ToResponse(envelope.Data.Attributes);
    }

    // Attributes as Renault sends them: the read fields fixed, the charge fields given as raw JSON
    // members (", \"plugStatus\": 1"), so missing and null values go through strict reading.
    private BatteryStatusResponse MapCharge(string chargeMembers)
    {
        var attributes = JsonSerializer.Deserialize<BatteryStatusAttributes>(
            $$"""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": 241{{chargeMembers}}}""",
            KamereonJson.Options
        );
        Assert.NotNull(attributes);
        return _mapping.ToResponse(attributes);
    }

    [Fact]
    public void Status_maps_unplugged_fixture()
    {
        var response = MapFixture("kamereon/battery-status.unplugged.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 85,
                RangeKm: 241,
                LastUpdateTime: new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc),
                ChargeState: ChargeState.Unplugged,
                ChargeTimeRemaining: null
            ),
            response
        );
    }

    [Fact]
    public void Status_maps_charge_ended_fixture()
    {
        var response = MapFixture("kamereon/battery-status.charge-ended.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 90,
                RangeKm: 275,
                LastUpdateTime: new DateTime(2026, 11, 30, 9, 3, 14, DateTimeKind.Utc),
                ChargeState: ChargeState.Complete,
                ChargeTimeRemaining: null
            ),
            response
        );
    }

    [Fact]
    public void Status_maps_scheduled_fixture_without_the_stale_remaining_time()
    {
        var response = MapFixture("kamereon/battery-status.scheduled.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 28,
                RangeKm: 76,
                LastUpdateTime: new DateTime(2026, 12, 21, 17, 51, 14, DateTimeKind.Utc),
                ChargeState: ChargeState.Scheduled,
                ChargeTimeRemaining: null
            ),
            response
        );
    }

    [Fact]
    public void Status_maps_waiting_for_current_fixture_without_the_previous_charges_remaining_time()
    {
        var response = MapFixture("kamereon/battery-status.waiting-for-current.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 26,
                RangeKm: 69,
                LastUpdateTime: new DateTime(2026, 12, 22, 12, 11, 48, DateTimeKind.Utc),
                ChargeState: ChargeState.WaitingForPower,
                ChargeTimeRemaining: null
            ),
            response
        );
    }

    [Fact]
    public void Status_maps_flap_open_fixture_as_unplugged()
    {
        // Unplugged with the charge flap open: chargingStatus 0.4, and plugStatus 0 decides.
        var response = MapFixture("kamereon/battery-status.flap-open.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 27,
                RangeKm: 72,
                LastUpdateTime: new DateTime(2026, 12, 21, 21, 32, 19, DateTimeKind.Utc),
                ChargeState: ChargeState.Unplugged,
                ChargeTimeRemaining: null
            ),
            response
        );
    }

    [Fact]
    public void Status_maps_upstream_charging_fixture_with_its_remaining_time_reported_at_the_timestamp()
    {
        // Another model's body: no chargingRemainingTimeLastUpdateDateTime, 145 minutes remaining.
        var response = MapFixture("upstream/kamereon/battery-status.charging.json");

        Assert.Equal(ChargeState.Charging, response.ChargeState);
        Assert.Equal(
            new BatteryStatusResponse.ChargeTimeRemainingObject(
                Minutes: 145,
                ReportedAt: new DateTime(2020, 1, 12, 21, 40, 16, DateTimeKind.Utc)
            ),
            response.ChargeTimeRemaining
        );
    }

    [Fact]
    public void Status_maps_charging_just_started_fixture_without_the_previous_charges_remaining_time()
    {
        var response = MapFixture("kamereon/battery-status.charging-just-started.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 26,
                RangeKm: 69,
                LastUpdateTime: new DateTime(2026, 12, 22, 12, 11, 56, DateTimeKind.Utc),
                ChargeState: ChargeState.Charging,
                ChargeTimeRemaining: null
            ),
            response
        );
        // Every charge starts like this, so it is not worth a warning.
        Assert.Empty(_logger.Collector.GetSnapshot());
    }

    [Fact]
    public void Status_maps_charging_fixture_with_its_remaining_time()
    {
        var response = MapFixture("kamereon/battery-status.charging.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 27,
                RangeKm: 71,
                LastUpdateTime: new DateTime(2026, 12, 22, 12, 13, 55, DateTimeKind.Utc),
                ChargeState: ChargeState.Charging,
                ChargeTimeRemaining: new BatteryStatusResponse.ChargeTimeRemainingObject(
                    Minutes: 137,
                    ReportedAt: new DateTime(2026, 12, 22, 12, 13, 55, DateTimeKind.Utc)
                )
            ),
            response
        );
    }

    [Fact]
    public void Status_maps_battery_autonomy_to_range_km()
    {
        var response = _mapping.ToResponse(new BatteryStatusAttributes(Timestamp, 85, 199));

        Assert.Equal(199, response.RangeKm);
    }

    [Fact]
    public void Status_passes_fractional_values_through_unrounded()
    {
        var response = _mapping.ToResponse(new BatteryStatusAttributes(Timestamp, 84.6, 240.5));

        Assert.Equal(84.6, response.BatteryLevel);
        Assert.Equal(240.5, response.RangeKm);
    }

    [Fact]
    public void Status_maps_last_update_time_as_utc()
    {
        var response = MapFixture("kamereon/battery-status.unplugged.json");

        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime.Kind);
    }

    [Fact]
    public void Status_converts_last_update_time_with_offset_to_utc()
    {
        var withOffset = new DateTimeOffset(2026, 11, 30, 16, 42, 22, TimeSpan.FromHours(2));

        var response = _mapping.ToResponse(new BatteryStatusAttributes(withOffset, 85, 241));

        Assert.Equal(new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc), response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime.Kind);
    }

    // State names, not ChargeState values: the enum is internal and theory parameters are public.
    public static TheoryData<string, string> PluggedInStates =>
        new()
        {
            { "1.0", nameof(ChargeState.Charging) },
            { "0.2", nameof(ChargeState.Complete) },
            { "0.1", nameof(ChargeState.Scheduled) },
            { "0.3", nameof(ChargeState.WaitingForPower) },
            { "0.0", nameof(ChargeState.NotCharging) },
            { "-1.0", nameof(ChargeState.Problem) },
        };

    [Theory]
    [MemberData(nameof(PluggedInStates))]
    public void Plugged_in_charging_status_maps_to_its_charge_state(string chargingStatus, string expected)
    {
        var response = MapCharge(
            $""", "plugStatus": 1, "chargingStatus": {chargingStatus}, "chargingRemainingTime": 30"""
        );

        Assert.Equal(Enum.Parse<ChargeState>(expected), response.ChargeState);
        Assert.Empty(_logger.Collector.GetSnapshot());
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("0.2")]
    [InlineData("0.4")]
    [InlineData("-1.4")]
    [InlineData("null")]
    public void Unplugged_wins_whatever_the_charging_status(string chargingStatus)
    {
        var response = MapCharge(
            $""", "plugStatus": 0, "chargingStatus": {chargingStatus}, "chargingRemainingTime": 30"""
        );

        Assert.Equal(ChargeState.Unplugged, response.ChargeState);
        Assert.Null(response.ChargeTimeRemaining);
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("0.0")]
    [InlineData("null")]
    public void A_plug_error_is_a_problem_whatever_the_charging_status(string chargingStatus)
    {
        var response = MapCharge(
            $""", "plugStatus": -1, "chargingStatus": {chargingStatus}, "chargingRemainingTime": 0"""
        );

        Assert.Equal(ChargeState.Problem, response.ChargeState);
    }

    public static TheoryData<string> UnmappedChargeFields =>
        new()
        {
            // Known codes, not observed on our car while plugged in: flap open, V2L, unavailable
            """, "plugStatus": 1, "chargingStatus": 0.4""",
            """, "plugStatus": 1, "chargingStatus": -1.4""",
            """, "plugStatus": 1, "chargingStatus": -1.1""",
            // Plug state unknown
            """, "plugStatus": -2147483648, "chargingStatus": 0.0""",
            // Codes nobody has documented
            """, "plugStatus": 1, "chargingStatus": 0.7""",
            """, "plugStatus": 2, "chargingStatus": 1.0""",
            // Missing or null
            """, "plugStatus": 1""",
            """, "chargingStatus": 1.0""",
            """, "plugStatus": 1, "chargingStatus": null""",
            """, "plugStatus": null, "chargingStatus": 1.0""",
            "",
        };

    [Theory]
    [MemberData(nameof(UnmappedChargeFields))]
    public void Unmapped_charge_fields_give_unknown_and_keep_the_battery_values(string chargeMembers)
    {
        var response = MapCharge(chargeMembers);

        Assert.Equal(ChargeState.Unknown, response.ChargeState);
        Assert.Null(response.ChargeTimeRemaining);
        Assert.Equal(85, response.BatteryLevel);
        Assert.Equal(241, response.RangeKm);
    }

    [Fact]
    public void Unmapped_charge_fields_log_a_warning_with_their_raw_values()
    {
        MapCharge(""", "plugStatus": 1, "chargingStatus": -1.4""");

        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Equal("1", record.GetStructuredStateValue("PlugStatus"));
        Assert.Equal("-1.4", record.GetStructuredStateValue("ChargingStatus"));
    }

    [Fact]
    public void Missing_charge_fields_are_logged_as_missing()
    {
        MapCharge("");

        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal("missing", record.GetStructuredStateValue("PlugStatus"));
        Assert.Equal("missing", record.GetStructuredStateValue("ChargingStatus"));
    }

    [Fact]
    public void Charging_passes_the_remaining_time_through_with_its_own_update_time()
    {
        var response = MapCharge(
            """, "plugStatus": 1, "chargingStatus": 1.0, "chargingRemainingTime": 85, "chargingRemainingTimeLastUpdateDateTime": "2026-11-30T13:00:00Z" """
        );

        Assert.Equal(
            new BatteryStatusResponse.ChargeTimeRemainingObject(
                Minutes: 85,
                ReportedAt: new DateTime(2026, 11, 30, 13, 0, 0, DateTimeKind.Utc)
            ),
            response.ChargeTimeRemaining
        );
        Assert.Equal(DateTimeKind.Utc, response.ChargeTimeRemaining?.ReportedAt.Kind);
    }

    [Fact]
    public void Charging_converts_a_remaining_time_update_time_with_offset_to_utc()
    {
        var response = MapCharge(
            """, "plugStatus": 1, "chargingStatus": 1.0, "chargingRemainingTime": 85, "chargingRemainingTimeLastUpdateDateTime": "2026-11-30T15:00:00+02:00" """
        );

        Assert.Equal(new DateTime(2026, 11, 30, 13, 0, 0, DateTimeKind.Utc), response.ChargeTimeRemaining?.ReportedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""", "chargingRemainingTimeLastUpdateDateTime": null""")]
    public void Charging_remaining_time_is_reported_at_the_timestamp_without_its_own_update_time(
        string updateTimeMember
    )
    {
        var response = MapCharge(
            $""", "plugStatus": 1, "chargingStatus": 1.0, "chargingRemainingTime": 85{updateTimeMember}"""
        );

        Assert.Equal(
            new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc),
            response.ChargeTimeRemaining?.ReportedAt
        );
        Assert.Empty(_logger.Collector.GetSnapshot());
    }

    [Fact]
    public void Charging_keeps_a_remaining_time_reported_together_with_the_charging_status()
    {
        var response = MapCharge(
            """, "plugStatus": 1, "chargingStatus": 1.0, "chargingStatusLastUpdateDateTime": "2026-11-30T13:00:00Z", "chargingRemainingTime": 85, "chargingRemainingTimeLastUpdateDateTime": "2026-11-30T13:00:00Z" """
        );

        Assert.Equal(85, response.ChargeTimeRemaining?.Minutes);
    }

    [Theory]
    [InlineData(""", "chargingRemainingTime": null""")]
    [InlineData("")]
    public void Charging_without_a_remaining_time_has_none_and_logs_a_warning(string remainingMember)
    {
        var response = MapCharge($""", "plugStatus": 1, "chargingStatus": 1.0{remainingMember}""");

        Assert.Equal(ChargeState.Charging, response.ChargeState);
        Assert.Null(response.ChargeTimeRemaining);
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
    }

    [Theory]
    [InlineData("0.2")]
    [InlineData("0.1")]
    [InlineData("0.3")]
    [InlineData("0.0")]
    public void Only_charging_has_a_remaining_time(string chargingStatus)
    {
        // The remaining time outlives the charge: the charge-ended capture still says 2 minutes.
        var response = MapCharge(
            $""", "plugStatus": 1, "chargingStatus": {chargingStatus}, "chargingRemainingTime": 2"""
        );

        Assert.Null(response.ChargeTimeRemaining);
    }
}
