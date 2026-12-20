using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Features.Battery;

/// <summary>Kamereon soc-levels → our response. Spec: BatteryLevelsMappingTests.</summary>
internal static class BatteryLevelsMapping
{
    // No range check: the car's levels are shown as they are, also when we wouldn't accept them.
    public static BatteryLevelsResponse ToResponse(KamereonSocLevelsResponse levels) =>
        new(
            ReserveLevel: levels.SocMin,
            ChargeLimit: levels.SocTarget,
            LastUpdateTime: levels.LastEnergyUpdateTimestamp.UtcDateTime
        );
}
