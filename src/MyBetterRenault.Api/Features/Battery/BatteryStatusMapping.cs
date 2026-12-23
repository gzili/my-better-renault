using System.Globalization;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Features.Battery;

/// <summary>
/// Kamereon battery-status → our response. Spec: BatteryStatusMappingTests; which codes are mapped
/// and why: docs/renault-contract.md#charge-state.
/// </summary>
internal sealed partial class BatteryStatusMapping(ILogger<BatteryStatusMapping> logger)
{
    public BatteryStatusResponse ToResponse(BatteryStatusAttributes attributes)
    {
        var chargeState = ChargeStateOf(attributes.PlugStatus, attributes.ChargingStatus);
        if (chargeState == ChargeState.Unknown)
        {
            LogUnmappedChargeState(Logged(attributes.PlugStatus), Logged(attributes.ChargingStatus));
        }

        BatteryStatusResponse.ChargeTimeRemainingObject? chargeTimeRemaining = null;
        if (chargeState == ChargeState.Charging)
        {
            chargeTimeRemaining = ChargeTimeRemainingOf(attributes);
            if (attributes.ChargingRemainingTime is null)
            {
                LogMissingRemainingTime();
            }
        }

        return new(
            BatteryLevel: attributes.BatteryLevel,
            RangeKm: attributes.BatteryAutonomy,
            LastUpdateTime: attributes.Timestamp.UtcDateTime,
            ChargeState: chargeState,
            ChargeTimeRemaining: chargeTimeRemaining
        );
    }

    private static ChargeState ChargeStateOf(double? plugStatus, double? chargingStatus) =>
        plugStatus switch
        {
            // Unplugged wins: a leftover charging code must not show a charge on an unplugged car.
            0 => ChargeState.Unplugged,
            -1 => ChargeState.Problem,
            1 => chargingStatus switch
            {
                1.0 => ChargeState.Charging,
                0.2 => ChargeState.Complete,
                0.1 => ChargeState.Scheduled,
                0.3 => ChargeState.WaitingForPower,
                0.0 => ChargeState.NotCharging,
                -1.0 => ChargeState.Problem,
                _ => ChargeState.Unknown,
            },
            _ => ChargeState.Unknown,
        };

    // Only while charging, and only if reported since the charging status: the remaining time outlives
    // the charge it belongs to, into the next one's first minutes
    // (docs/renault-contract.md#a-charge-in-progress). The timestamp stands in for its own update time
    // when the car doesn't send one.
    private static BatteryStatusResponse.ChargeTimeRemainingObject? ChargeTimeRemainingOf(
        BatteryStatusAttributes attributes
    )
    {
        // False when either time is missing: then we can't tell, and show the figure.
        var isStale = attributes.ChargingRemainingTimeLastUpdateDateTime < attributes.ChargingStatusLastUpdateDateTime;

        return attributes.ChargingRemainingTime is { } minutes && !isStale
            ? new BatteryStatusResponse.ChargeTimeRemainingObject(
                minutes,
                (attributes.ChargingRemainingTimeLastUpdateDateTime ?? attributes.Timestamp).UtcDateTime
            )
            : null;
    }

    private static string Logged(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "missing";

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Battery status has a charge state the app doesn't map (plugStatus {PlugStatus}, chargingStatus {ChargingStatus}); showing it as unknown."
    )]
    private partial void LogUnmappedChargeState(string plugStatus, string chargingStatus);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Battery status reports charging without a chargingRemainingTime; no remaining time."
    )]
    private partial void LogMissingRemainingTime();
}
