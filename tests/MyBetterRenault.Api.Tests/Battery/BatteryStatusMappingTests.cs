using System.Text.Json;
using MyBetterRenault.Api.Features.Battery;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Battery;

public sealed class BatteryStatusMappingTests
{
    private static readonly DateTimeOffset Timestamp = new(2026, 11, 30, 14, 42, 22, TimeSpan.Zero);

    private static BatteryStatusResponse MapFixture(string name)
    {
        var envelope = JsonSerializer.Deserialize<KamereonResponse<BatteryStatusAttributes>>(
            Fixtures.Read(name), KamereonJson.Options);
        Assert.NotNull(envelope);
        return BatteryStatusMapping.ToResponse(envelope.Data.Attributes);
    }

    [Fact]
    public void Status_maps_unplugged_fixture()
    {
        var response = MapFixture("kamereon/battery-status.unplugged.json");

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
        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(Timestamp, 85, 199));

        Assert.Equal(199, response.RangeKm);
    }

    [Fact]
    public void Status_passes_fractional_values_through_unrounded()
    {
        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(Timestamp, 84.6, 240.5));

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

        var response = BatteryStatusMapping.ToResponse(new BatteryStatusAttributes(withOffset, 85, 241));

        Assert.Equal(new DateTime(2026, 11, 30, 14, 42, 22, DateTimeKind.Utc), response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime.Kind);
    }
}
