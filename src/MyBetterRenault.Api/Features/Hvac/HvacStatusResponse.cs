namespace MyBetterRenault.Api.Features.Hvac;

internal enum HvacState
{
    On,
    Off,
}

/// <param name="State">Whether the car reports HVAC running.</param>
/// <param name="LastUpdateTime">
/// When the car last reported a change (UTC). Only compare with other values of this same field.
/// </param>
/// <param name="InternalTemperature">
/// Renault's <c>internalTemperature</c> in °C, named verbatim: the cabin temperature at the last HVAC
/// start or stop (docs/renault-contract.md#internaltemperature-the-cabin-sampled-on-hvac-commands).
/// </param>
/// <param name="SocThreshold">Battery % at or below which the car likely refuses HVAC.</param>
internal sealed record HvacStatusResponse(
    HvacState State,
    DateTime LastUpdateTime,
    double InternalTemperature,
    double SocThreshold
);
