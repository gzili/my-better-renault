namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// <c>car-adapter/v1/…/hvac-status</c> attributes, exactly as Renault names them. No interpretation
/// here; see <c>HvacStatusMapping</c> and docs/renault-cli-contract.md#hvac-status.
/// </summary>
internal sealed record HvacStatusAttributes(
    double InternalTemperature,
    KamereonHvacStatus HvacStatus,
    double SocThreshold,
    DateTimeOffset LastUpdateTime);

internal enum KamereonHvacStatus
{
    On,
    Off,
}
