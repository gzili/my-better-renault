using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// Non-zero CLI exit → error code. Only <c>upstream_error</c> for now: rules for
/// <c>auth_required</c>/<c>rate_limited</c>/<c>cli_unavailable</c> wait for captured error stderr
/// (roadmap M1); never guess them. Spec: CliErrorClassifierTests.
/// </summary>
internal static class CliErrorClassifier
{
    public static string Classify(int exitCode, string stderr)
    {
        ArgumentOutOfRangeException.ThrowIfZero(exitCode);
        _ = stderr;
        return ApiErrorCodes.UpstreamError;
    }
}
