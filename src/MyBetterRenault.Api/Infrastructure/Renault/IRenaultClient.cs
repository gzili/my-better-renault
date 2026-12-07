using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// The seam to Renault. Queries return the unwrapped, non-null Kamereon attributes; every failure
/// is a <see cref="RenaultException"/> carrying an <c>ApiErrorCodes</c> value.
/// </summary>
/// <remarks>
/// Commands take no <see cref="CancellationToken"/> on purpose: a half-sent command is the worst
/// outcome, so they run to completion or timeout even if the client goes away.
/// </remarks>
internal interface IRenaultClient
{
    Task<HvacStatusAttributes> GetHvacStatusAsync(CancellationToken cancellationToken);

    Task<BatteryStatusAttributes> GetBatteryStatusAsync(CancellationToken cancellationToken);

    Task StartHvacAsync(int temperature);

    Task StopHvacAsync();
}
