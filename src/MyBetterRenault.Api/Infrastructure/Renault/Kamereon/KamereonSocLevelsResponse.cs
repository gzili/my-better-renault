namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// <c>kcm/v1/…/ev/soc-levels</c>'s body, exactly as Renault names its fields. Unlike the car-adapter
/// reads it has no <c>data.attributes</c> envelope. No interpretation here; see
/// <c>BatteryLevelsMapping</c> and docs/renault-contract.md#battery-levels.
/// </summary>
internal sealed record KamereonSocLevelsResponse(
    DateTimeOffset LastEnergyUpdateTimestamp,
    double SocMin,
    double SocTarget
);
