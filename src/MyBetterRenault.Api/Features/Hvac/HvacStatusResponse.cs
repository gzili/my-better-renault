namespace MyBetterRenault.Api.Features.Hvac;

internal enum HvacState
{
    On,
    Off,
    Unknown,
}

/// <param name="State">Whether the car reports HVAC running.</param>
/// <param name="LastUpdateTime">
/// When the car last reported a change (UTC). Only compare with other values of this same field.
/// </param>
/// <param name="OutsideTemperature">Outside temperature in °C.</param>
/// <param name="SocThreshold">Battery % at or below which the car likely refuses HVAC.</param>
internal sealed record HvacStatusResponse(
    HvacState State,
    DateTime? LastUpdateTime,
    double? OutsideTemperature,
    double? SocThreshold);
