using System.Text.Json.Serialization;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// <c>car-adapter/v1/…/hvac-status</c> attributes, exactly as Renault names them. No interpretation
/// here; see <c>HvacStatusMapping</c> and docs/renault-cli-contract.md#hvac-status.
/// </summary>
internal sealed record HvacStatusAttributes(
    [property: JsonPropertyName("internalTemperature")] double? InternalTemperature,
    [property: JsonPropertyName("hvacStatus")] string? HvacStatus,
    [property: JsonPropertyName("socThreshold")] double? SocThreshold,
    [property: JsonPropertyName("lastUpdateTime")] DateTimeOffset? LastUpdateTime);
