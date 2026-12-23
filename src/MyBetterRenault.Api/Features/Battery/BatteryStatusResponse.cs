namespace MyBetterRenault.Api.Features.Battery;

internal enum ChargeState
{
    Unplugged,
    NotCharging,
    Scheduled,
    WaitingForPower,
    Charging,
    Complete,
    Problem,
    Unknown,
}

/// <param name="BatteryLevel">Battery charge in percent.</param>
/// <param name="RangeKm">Estimated range in km.</param>
/// <param name="LastUpdateTime">
/// When the car last reported a change (UTC). Only compare with other values of this same field.
/// </param>
/// <param name="ChargeState">
/// Plug and charging state combined. <c>unknown</c> when the car reports something the app doesn't map.
/// </param>
/// <param name="ChargeTimeRemaining">
/// The car's estimate of the charge's remaining time. Only while <c>charging</c>, and null then too
/// when the car reports none or hasn't updated it for this charge yet.
/// </param>
internal sealed record BatteryStatusResponse(
    double BatteryLevel,
    double RangeKm,
    DateTime LastUpdateTime,
    ChargeState ChargeState,
    BatteryStatusResponse.ChargeTimeRemainingObject? ChargeTimeRemaining
)
{
    /// <param name="Minutes">Minutes left, as of <paramref name="ReportedAt"/>.</param>
    /// <param name="ReportedAt">
    /// When the car reported it (UTC). Not counted down: the minutes are only as fresh as the report.
    /// </param>
    internal sealed record ChargeTimeRemainingObject(double Minutes, DateTime ReportedAt);
}
