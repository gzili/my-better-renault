namespace MyBetterRenault.Api.Features.Battery;

/// <param name="ReserveLevel">Battery % below which the car no longer starts scheduled preconditioning.</param>
/// <param name="ChargeLimit">Battery % at which charging stops.</param>
/// <param name="LastUpdateTime">
/// When the levels were last changed (UTC). Only compare with other values of this same field.
/// </param>
internal sealed record BatteryLevelsResponse(double ReserveLevel, double ChargeLimit, DateTime LastUpdateTime);
