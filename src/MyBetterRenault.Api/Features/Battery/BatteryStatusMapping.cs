using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Features.Battery;

/// <summary>
/// Kamereon battery-status → our response. Never throws: missing values become <c>null</c>.
/// Spec: BatteryStatusMappingTests.
/// </summary>
internal static class BatteryStatusMapping
{
    public static BatteryStatusResponse ToResponse(BatteryStatusAttributes attributes) =>
        new(
            BatteryLevel: attributes.BatteryLevel,
            RangeKm: attributes.BatteryAutonomy,
            LastUpdateTime: attributes.Timestamp?.UtcDateTime);
}
