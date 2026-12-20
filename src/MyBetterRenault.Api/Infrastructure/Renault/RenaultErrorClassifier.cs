using System.Text.Json;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <param name="RenaultErrorCode"><c>errors[0].errorCode</c>, if the body has one; for the log line.</param>
/// <param name="ApiErrorCode">Our code, once no retry is left.</param>
/// <param name="RetryWithFreshJwt">The JWT was rejected: drop it, fetch a new one, and retry once.</param>
internal sealed record KamereonError(string? RenaultErrorCode, string ApiErrorCode, bool RetryWithFreshJwt);

/// <summary>
/// A non-2xx Kamereon response → <see cref="KamereonError"/>. Rules exist only for observed
/// responses and key on the Kamereon <c>errorCode</c>, like renault-api, never on the HTTP status.
/// Spec: RenaultErrorClassifierTests.
/// </summary>
internal static class RenaultErrorClassifier
{
    private const string Unauthorized = "err.func.wired.unauthorized";
    private const string Overloaded = "err.func.wired.overloaded";

    public static KamereonError Classify(int httpStatus, string body)
    {
        if (httpStatus is >= 200 and < 300)
        {
            throw new ArgumentOutOfRangeException(
                nameof(httpStatus),
                httpStatus,
                "Only failed responses are classified."
            );
        }

        var renaultErrorCode = ReadErrorCode(body);
        return renaultErrorCode switch
        {
            // Rejected again with a fresh JWT → upstream_error: Gigya just accepted the token.
            Unauthorized => new KamereonError(renaultErrorCode, ApiErrorCodes.UpstreamError, RetryWithFreshJwt: true),
            Overloaded => new KamereonError(renaultErrorCode, ApiErrorCodes.RateLimited, RetryWithFreshJwt: false),
            _ => new KamereonError(renaultErrorCode, ApiErrorCodes.UpstreamError, RetryWithFreshJwt: false),
        };
    }

    // Lenient on purpose: a body without a readable code is simply "no code" → upstream_error.
    private static string? ReadErrorCode(string body)
    {
        try
        {
            return JsonSerializer
                .Deserialize<KamereonErrorResponse>(body, KamereonJson.Options)
                ?.Errors?.FirstOrDefault()
                ?.ErrorCode;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
