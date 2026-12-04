using System.Text.Json;
using MyBetterRenault.Api.Features.Hvac;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Hvac;

public sealed class HvacStatusMappingTests
{
    private static HvacStatusResponse MapFixture(string name)
    {
        var envelope = JsonSerializer.Deserialize<KamereonResponse<HvacStatusAttributes>>(Fixtures.Read(name));
        var attributes = envelope?.Data?.Attributes;
        Assert.NotNull(attributes);
        return HvacStatusMapping.ToResponse(attributes);
    }

    [Fact]
    public void Status_maps_on_fixture()
    {
        var response = MapFixture("hvac-status.on.stdout.json");

        Assert.Equal(
            new HvacStatusResponse(
                HvacState.On,
                new DateTime(2026, 12, 1, 6, 24, 22, DateTimeKind.Utc),
                OutsideTemperature: -5.0,
                SocThreshold: 15.0),
            response);
    }

    [Fact]
    public void Status_maps_off_fixture()
    {
        var response = MapFixture("hvac-status.off.stdout.json");

        Assert.Equal(
            new HvacStatusResponse(
                HvacState.Off,
                new DateTime(2026, 11, 30, 14, 6, 31, DateTimeKind.Utc),
                OutsideTemperature: -4.0,
                SocThreshold: 15.0),
            response);
    }

    [Fact]
    public void Status_maps_internal_temperature_to_outside_temperature()
    {
        // Renault's internalTemperature is the outside temperature (docs/renault-cli-contract.md).
        var response = HvacStatusMapping.ToResponse(new HvacStatusAttributes(-5.0, "on", null, null));

        Assert.Equal(-5.0, response.OutsideTemperature);
    }

    [Fact]
    public void Status_maps_last_update_time_as_utc()
    {
        var response = MapFixture("hvac-status.on.stdout.json");

        Assert.NotNull(response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime.Value.Kind);
    }

    [Fact]
    public void Status_converts_last_update_time_with_offset_to_utc()
    {
        var withOffset = new DateTimeOffset(2026, 12, 1, 8, 24, 22, TimeSpan.FromHours(2));

        var response = HvacStatusMapping.ToResponse(new HvacStatusAttributes(null, "on", null, withOffset));

        Assert.Equal(new DateTime(2026, 12, 1, 6, 24, 22, DateTimeKind.Utc), response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime!.Value.Kind);
    }

    [Fact]
    public void Status_maps_unknown_hvac_value_to_unknown()
    {
        var response = MapFixture("hvac-status.unknown-value.stdout.json");

        Assert.Equal(HvacState.Unknown, response.State);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ON")]
    [InlineData(" on")]
    public void Status_maps_missing_or_unexpected_hvac_value_to_unknown(string? hvacStatus)
    {
        var response = HvacStatusMapping.ToResponse(new HvacStatusAttributes(-5.0, hvacStatus, 15.0, null));

        Assert.Equal(HvacState.Unknown, response.State);
    }

    [Fact]
    public void Status_maps_missing_fields_to_null()
    {
        var response = MapFixture("hvac-status.missing-fields.stdout.json");

        Assert.Equal(
            new HvacStatusResponse(
                HvacState.On,
                new DateTime(2026, 12, 1, 6, 24, 22, DateTimeKind.Utc),
                OutsideTemperature: null,
                SocThreshold: null),
            response);
    }

    [Fact]
    public void Status_maps_empty_attributes_to_unknown_with_nulls()
    {
        var response = HvacStatusMapping.ToResponse(new HvacStatusAttributes(null, null, null, null));

        Assert.Equal(new HvacStatusResponse(HvacState.Unknown, null, null, null), response);
    }
}
