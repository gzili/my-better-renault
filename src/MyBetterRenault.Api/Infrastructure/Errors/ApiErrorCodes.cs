namespace MyBetterRenault.Api.Infrastructure.Errors;

/// <summary>
/// Stable values of the ProblemDetails <c>code</c> extension. The frontend switches on these.
/// See the error contract in docs/architecture.md#errors.
/// </summary>
internal static class ApiErrorCodes
{
    public const string CliUnavailable = "cli_unavailable";
    // Raised only by the native client, which isn't wired in yet; replaces cli_unavailable in M10 slice 4.
    public const string RenaultNotConfigured = "renault_not_configured";
    public const string AuthRequired = "auth_required";
    public const string Busy = "busy";
    public const string RateLimited = "rate_limited";
    public const string UpstreamError = "upstream_error";
    public const string UnexpectedResponse = "unexpected_response";
    public const string UpstreamTimeout = "upstream_timeout";
    public const string Validation = "validation";
    public const string NotFound = "not_found";
    public const string Internal = "internal";

    /// <summary>HTTP status and a short fixed title per code, mirroring the table in docs/architecture.md#errors.</summary>
    /// <remarks>Titles are not product copy: the frontend switches on <c>code</c> and owns the wording.</remarks>
    public static (int Status, string Title) Describe(string code) => code switch
    {
        CliUnavailable => (StatusCodes.Status503ServiceUnavailable, "The Renault CLI is unavailable"),
        RenaultNotConfigured => (StatusCodes.Status503ServiceUnavailable, "Renault access is not configured"),
        AuthRequired => (StatusCodes.Status503ServiceUnavailable, "The Renault login needs renewing"),
        Busy => (StatusCodes.Status503ServiceUnavailable, "Another Renault request is still running"),
        RateLimited => (StatusCodes.Status429TooManyRequests, "Renault rate-limited the request"),
        UpstreamError => (StatusCodes.Status502BadGateway, "The Renault request failed"),
        UnexpectedResponse => (StatusCodes.Status502BadGateway, "Renault returned an unexpected response"),
        UpstreamTimeout => (StatusCodes.Status504GatewayTimeout, "The Renault request timed out"),
        Validation => (StatusCodes.Status400BadRequest, "The request is invalid"),
        NotFound => (StatusCodes.Status404NotFound, "Not Found"),
        Internal => (StatusCodes.Status500InternalServerError, "An unexpected error occurred"),
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Not an ApiErrorCodes value."),
    };
}
