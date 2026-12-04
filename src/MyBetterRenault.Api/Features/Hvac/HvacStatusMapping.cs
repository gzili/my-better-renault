using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Features.Hvac;

/// <summary>
/// Kamereon hvac-status → our response. Never throws: unexpected or missing values become
/// <see cref="HvacState.Unknown"/> or <c>null</c>. Spec: HvacStatusMappingTests.
/// </summary>
internal static class HvacStatusMapping
{
    public static HvacStatusResponse ToResponse(HvacStatusAttributes attributes) =>
        new(
            State: attributes.HvacStatus switch
            {
                "on" => HvacState.On,
                "off" => HvacState.Off,
                _ => HvacState.Unknown,
            },
            LastUpdateTime: attributes.LastUpdateTime?.UtcDateTime,
            // Renault's "internalTemperature" is the OUTSIDE temperature. Do not "fix" this; the
            // evidence is in docs/renault-cli-contract.md#internaltemperature-is-outside-temperature.
            OutsideTemperature: attributes.InternalTemperature,
            SocThreshold: attributes.SocThreshold);
}
