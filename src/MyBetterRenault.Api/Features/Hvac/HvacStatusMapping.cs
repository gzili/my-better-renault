using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Features.Hvac;

/// <summary>Kamereon hvac-status → our response. Spec: HvacStatusMappingTests.</summary>
internal static class HvacStatusMapping
{
    public static HvacStatusResponse ToResponse(HvacStatusAttributes attributes) =>
        new(
            State: attributes.HvacStatus switch
            {
                KamereonHvacStatus.On => HvacState.On,
                KamereonHvacStatus.Off => HvacState.Off,
                _ => throw new ArgumentOutOfRangeException(nameof(attributes), attributes.HvacStatus, null),
            },
            LastUpdateTime: attributes.LastUpdateTime.UtcDateTime,
            InternalTemperature: attributes.InternalTemperature,
            SocThreshold: attributes.SocThreshold
        );
}
