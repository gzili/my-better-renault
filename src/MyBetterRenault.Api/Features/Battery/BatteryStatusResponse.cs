namespace MyBetterRenault.Api.Features.Battery;

/// <param name="BatteryLevel">Battery charge in percent.</param>
/// <param name="RangeKm">Estimated range in km.</param>
/// <param name="LastUpdateTime">
/// When the car last reported a change (UTC). Only compare with other values of this same field.
/// </param>
internal sealed record BatteryStatusResponse(
    double? BatteryLevel,
    double? RangeKm,
    DateTime? LastUpdateTime);
