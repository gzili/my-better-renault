using System.ComponentModel.DataAnnotations;

namespace MyBetterRenault.Api.Features.Hvac;

/// <param name="Temperature">
/// Target cabin temperature in whole °C. The 18–25 range is our UI's choice; what Renault accepts
/// is still an open probe (docs/renault-cli-contract.md#open-probes-roadmap-m1).
/// </param>
/// <remarks>
/// Public on purpose: the minimal-API validation source generator silently skips internal types,
/// and then <c>[Range]</c> is never checked (pinned by HvacCommandEndpointTests).
/// </remarks>
public sealed record StartHvacRequest([property: Range(18, 25)] int Temperature);
