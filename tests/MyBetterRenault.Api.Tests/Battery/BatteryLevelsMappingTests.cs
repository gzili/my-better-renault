using MyBetterRenault.Api.Features.Battery;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Tests.Battery;

public sealed class BatteryLevelsMappingTests
{
    [Fact]
    public void Levels_map_the_minimum_to_the_reserve_and_the_target_to_the_charge_limit()
    {
        var response = BatteryLevelsMapping.ToResponse(
            new KamereonSocLevelsResponse(
                new DateTimeOffset(2026, 12, 7, 21, 31, 44, TimeSpan.FromHours(1)),
                SocMin: 15,
                SocTarget: 80
            )
        );

        Assert.Equal(15, response.ReserveLevel);
        Assert.Equal(80, response.ChargeLimit);
        Assert.Equal(new DateTime(2026, 12, 7, 20, 31, 44, DateTimeKind.Utc), response.LastUpdateTime);
        Assert.Equal(DateTimeKind.Utc, response.LastUpdateTime.Kind);
    }

    [Fact]
    public void Levels_the_app_would_not_accept_are_passed_through()
    {
        var response = BatteryLevelsMapping.ToResponse(
            new KamereonSocLevelsResponse(DateTimeOffset.UnixEpoch, SocMin: 3, SocTarget: 52.5)
        );

        Assert.Equal(3, response.ReserveLevel);
        Assert.Equal(52.5, response.ChargeLimit);
    }
}
