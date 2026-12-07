using System.Text.Json.Serialization;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// <c>car-adapter/v2/…/battery-status</c> attributes the app reads, exactly as Renault names them.
/// The rest (plug and charging state) is unused but still logged raw by <c>CliRenaultClient</c>.
/// No interpretation here; see <c>BatteryStatusMapping</c> and docs/renault-cli-contract.md#battery-status.
/// </summary>
internal sealed record BatteryStatusAttributes(
    [property: JsonPropertyName("timestamp")] DateTimeOffset? Timestamp,
    [property: JsonPropertyName("batteryLevel")] double? BatteryLevel,
    [property: JsonPropertyName("batteryAutonomy")] double? BatteryAutonomy);
