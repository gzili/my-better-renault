using System.ComponentModel.DataAnnotations;
using MyBetterRenault.Api.Infrastructure.Validation;

namespace MyBetterRenault.Api.Features.Battery;

/// <param name="ReserveLevel">
/// Battery % below which the car no longer starts scheduled preconditioning. In steps of 5.
/// </param>
/// <param name="ChargeLimit">Battery % at which charging stops. In steps of 5.</param>
/// <remarks>
/// The ranges and the step are the official app's (docs/renault-contract.md#battery-levels).
/// Public on purpose: the minimal-API validation source generator silently skips internal types.
/// </remarks>
public sealed record SetBatteryLevelsRequest(
    [property: Range(15, 45), MultipleOf(5)] int ReserveLevel,
    [property: Range(55, 100), MultipleOf(5)] int ChargeLimit
);
