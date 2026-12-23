namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// <c>car-adapter/v2/…/battery-status</c> attributes the app reads, exactly as Renault names them.
/// No interpretation here; see <c>BatteryStatusMapping</c> and docs/renault-contract.md#battery-status.
/// </summary>
/// <remarks>
/// The charge fields are optional on purpose: a missing one degrades the charge state instead of
/// failing the read (docs/renault-contract.md#parsing).
/// </remarks>
internal sealed record BatteryStatusAttributes(
    DateTimeOffset Timestamp,
    double BatteryLevel,
    double BatteryAutonomy,
    double? PlugStatus = null,
    double? ChargingStatus = null,
    DateTimeOffset? ChargingStatusLastUpdateDateTime = null,
    double? ChargingRemainingTime = null,
    DateTimeOffset? ChargingRemainingTimeLastUpdateDateTime = null
);
