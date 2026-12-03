namespace MyBetterRenault.Api.Infrastructure.Errors;

/// <summary>
/// Stable values of the ProblemDetails <c>code</c> extension. The frontend switches on these.
/// See the error contract in src/MyBetterRenault.Api/AGENTS.md.
/// </summary>
internal static class ApiErrorCodes
{
    public const string CliUnavailable = "cli_unavailable";
    public const string AuthRequired = "auth_required";
    public const string Busy = "busy";
    public const string RateLimited = "rate_limited";
    public const string UpstreamError = "upstream_error";
    public const string UpstreamTimeout = "upstream_timeout";
    public const string Validation = "validation";
    public const string NotFound = "not_found";
    public const string Internal = "internal";
}
