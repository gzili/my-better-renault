namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// Kamereon's error body, <c>{"errors": [{"errorCode": …}]}</c>; only the codes are read
/// (the raw body is logged redacted).
/// </summary>
internal sealed record KamereonErrorResponse(IEnumerable<KamereonErrorResponse.Error>? Errors = null)
{
    internal sealed record Error(string ErrorCode);
}
