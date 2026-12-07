using System.Text.Json;
using MyBetterRenault.Api.Features.Battery;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Battery;

public sealed class BatteryStatusMappingTests
{
    private static BatteryStatusResponse MapFixture(string name)
    {
        var envelope = JsonSerializer.Deserialize<KamereonResponse<BatteryStatusAttributes>>(Fixtures.Read(name));
        var attributes = envelope?.Data?.Attributes;
        Assert.NotNull(attributes);
        return BatteryStatusMapping.ToResponse(attributes);
    }

    [Fact]
    public void Status_maps_unplugged_fixture()
    {
        var response = MapFixture("battery-status.unplugged.stdout.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: 85,
                RangeKm: 241,
                LastUpdateTime: new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc)),
            response);
    }

    [Fact]
    public void Status_maps_battery_autonomy_to_range_km()
    {
        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(null, null, 241));

        Assert.Equal(241, response.RangeKm);
    }

    [Fact]
    public void Status_passes_fractional_values_through_unrounded()
    {
        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(null, 84.6, 240.5));

        Assert.Equal(84.6, response.BatteryLevel);
        Assert.Equal(240.5, response.RangeKm);
    }

    [Fact]
    public void Status_maps_last_update_time_as_utc()
    {
        var response = MapFixture("battery-status.unplugged.stdout.json");

        Assert.NotNull(response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime.Value.Kind);
    }

    [Fact]
    public void Status_converts_last_update_time_with_offset_to_utc()
    {
        var withOffset = new DateTimeOffset(2026, 11, 30, 16, 42, 22, TimeSpan.FromHours(2));

        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(withOffset, 85, 241));

        Assert.Equal(new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc), response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime!.Value.Kind);
    }

    [Fact]
    public void Status_maps_missing_fields_to_null()
    {
        var response = MapFixture("battery-status.missing-fields.stdout.json");

        Assert.Equal(
            new BatteryStatusResponse(
                BatteryLevel: null,
                RangeKm: null,
                LastUpdateTime: new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc)),
            response);
    }

    [Fact]
    public void Status_maps_empty_attributes_to_nulls()
    {
        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(null, null, null));

        Assert.Equal(new BatteryStatusResponse(null, null, null), response);
    }
}
