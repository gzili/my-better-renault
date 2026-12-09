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
            // Renault's "internalTemperature" is the OUTSIDE temperature. Do not "fix" this; the
            // evidence is in docs/renault-cli-contract.md#internaltemperature-is-outside-temperature.
            OutsideTemperature: attributes.InternalTemperature,
            SocThreshold: attributes.SocThreshold);
}
