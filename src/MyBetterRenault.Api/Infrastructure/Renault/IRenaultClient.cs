using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// The seam to Renault. Queries return the unwrapped, non-null Kamereon attributes; every failure
/// is a <see cref="RenaultException"/> carrying an <c>ApiErrorCodes</c> value.
/// </summary>
internal interface IRenaultClient
{
    Task<HvacStatusAttributes> GetHvacStatusAsync(CancellationToken cancellationToken);
}
