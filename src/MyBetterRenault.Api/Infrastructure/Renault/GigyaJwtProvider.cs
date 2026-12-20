using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>The short-lived Gigya JWT that Kamereon requests carry.</summary>
internal interface IGigyaJwtSource
{
    /// <summary>A JWT that is not stale, fetched if needed.</summary>
    /// <param name="cancellationToken">Stops this caller's wait only, never a fetch other callers share.</param>
    /// <exception cref="RenaultException">The credential file's codes, <c>auth_required</c>, <c>upstream_error</c> or <c>upstream_timeout</c>.</exception>
    Task<string> GetAsync(CancellationToken cancellationToken);

    /// <summary>Drops the cached JWT if it is still <paramref name="rejectedJwt"/>, so two concurrent rejections cause one fetch.</summary>
    void Invalidate(string rejectedJwt);
}

/// <summary>
/// Fetches JWTs with Gigya's <c>accounts.getJWT</c> and holds them in memory only (ADR 0009, "JWT").
/// Spec: GigyaJwtProviderTests.
/// </summary>
/// <remarks>
/// The lifetime is the token's <c>exp − iat</c>, timed from the fetch on the monotonic clock: both
/// claims come from Gigya's clock, so clock skew cancels out and a wall-clock jump at boot is harmless.
/// Gigya bodies are never logged: a success body is the token.
/// </remarks>
internal sealed partial class GigyaJwtProvider(
    IHttpClientFactory httpClientFactory,
    CredentialFile credentialFile,
    RenaultLimits limits,
    TimeProvider timeProvider,
    ILogger<GigyaJwtProvider> logger
) : IGigyaJwtSource
{
    public const string HttpClientName = "Gigya";

    private const int RequestedLifetimeSeconds = 900;
    private static readonly TimeSpan StaleEarly = TimeSpan.FromSeconds(60);

    // Gigya's "Unauthorized user" and "Unverified user": the login token is no good, run renault-api login.
    private static readonly int[] LoginRejectedCodes = [403005, 403013];

    private static readonly JsonSerializerOptions StrictJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly Lock _lock = new();
    private CachedJwt? _cached;
    private Task<CachedJwt>? _fetch;

    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var credentials = credentialFile.Read();
        Task<CachedJwt> fetch;
        lock (_lock)
        {
            if (
                _cached is { } cached
                && cached.LoginToken == credentials.LoginToken
                && timeProvider.GetElapsedTime(cached.FetchedAt) < cached.FreshFor
            )
            {
                return cached.Jwt;
            }

            _cached = null;
            fetch = _fetch ??= FetchAsync(credentials);
        }

        return (await fetch.WaitAsync(cancellationToken)).Jwt;
    }

    public void Invalidate(string rejectedJwt)
    {
        lock (_lock)
        {
            if (_cached?.Jwt == rejectedJwt)
            {
                _cached = null;
            }
        }
    }

    /// <remarks>
    /// Runs under its own timeout and no caller's token: callers only stop waiting. Started under
    /// <see cref="_lock"/>; the yield makes sure <see cref="_fetch"/> is set before the fetch can finish
    /// and clear it.
    /// </remarks>
    private async Task<CachedJwt> FetchAsync(RenaultCredentials credentials)
    {
        await Task.Yield();
        try
        {
            var jwt = await FetchAndLogAsync(credentials);
            lock (_lock)
            {
                _cached = jwt;
            }

            return jwt;
        }
        finally
        {
            lock (_lock)
            {
                _fetch = null;
            }
        }
    }

    private async Task<CachedJwt> FetchAndLogAsync(RenaultCredentials credentials)
    {
        var startedAt = timeProvider.GetTimestamp();
        var outcome = new FetchOutcome();
        try
        {
            var jwt = await RequestJwtAsync(credentials, outcome);
            var lifetime = ReadLifetime(jwt);
            outcome.LifetimeSeconds = (long)lifetime.TotalSeconds;
            return new CachedJwt(jwt, credentials.LoginToken, startedAt, lifetime - StaleEarly);
        }
        catch (RenaultException ex)
        {
            outcome.ErrorCode = ex.Code;
            throw;
        }
        finally
        {
            var durationMs = (long)timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
            LogFetch(
                logger,
                outcome.ErrorCode is null ? LogLevel.Information : LogLevel.Warning,
                outcome.ErrorCode is null ? "succeeded" : "failed",
                durationMs,
                outcome.LifetimeSeconds,
                outcome.HttpStatus,
                outcome.GigyaErrorCode,
                outcome.GigyaErrorDetails,
                outcome.ErrorCode
            );
        }
    }

    private async Task<string> RequestJwtAsync(RenaultCredentials credentials, FetchOutcome outcome)
    {
        using var timeout = new CancellationTokenSource(limits.OperationTimeout, timeProvider);
        using var content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["ApiKey"] = credentials.GigyaApiKey,
                ["login_token"] = credentials.LoginToken,
                ["fields"] = "data.personId,data.gigyaDataCenter",
                ["expiration"] = RequestedLifetimeSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            }
        );

        string body;
        try
        {
            using var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.PostAsync(
                $"{credentials.GigyaRootUrl}/accounts.getJWT",
                content,
                timeout.Token
            );
            outcome.HttpStatus = (int)response.StatusCode;
            body = await response.Content.ReadAsStringAsync(timeout.Token);
            return ReadIdToken(body, response.IsSuccessStatusCode, outcome);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new RenaultException(ApiErrorCodes.UpstreamTimeout, "The Gigya JWT fetch ran out of time.");
        }
        catch (HttpRequestException ex)
        {
            // Not the exception itself: its message can name the host.
            throw new RenaultException(
                ApiErrorCodes.UpstreamError,
                $"The Gigya JWT fetch failed to connect ({ex.HttpRequestError})."
            );
        }
    }

    /// <remarks>Gigya's <c>errorCode</c> decides before the HTTP status, as in renault-api.</remarks>
    private static string ReadIdToken(string body, bool isSuccessStatus, FetchOutcome outcome)
    {
        GigyaJwtResponse response;
        try
        {
            response = JsonSerializer.Deserialize<GigyaJwtResponse>(body, StrictJsonOptions)
                ?? throw new JsonException("The body is JSON null.");
        }
        catch (JsonException)
        {
            throw Failed("Gigya returned no JSON object with an error code.");
        }

        outcome.GigyaErrorCode = response.ErrorCode;
        if (response.ErrorCode != 0)
        {
            outcome.GigyaErrorDetails = response.ErrorDetails is null
                ? null
                : LogRedactor.Redact(response.ErrorDetails);
            throw LoginRejectedCodes.Contains(response.ErrorCode)
                ? new RenaultException(
                    ApiErrorCodes.AuthRequired,
                    $"Gigya rejected the login token ({response.ErrorCode}): run renault-api login."
                )
                : Failed($"Gigya returned error code {response.ErrorCode}.");
        }

        if (!isSuccessStatus)
        {
            throw Failed("Gigya returned error code 0 with a failed HTTP status.");
        }

        return response.IdToken ?? throw Failed("Gigya returned no id_token.");
    }

    /// <summary><c>exp − iat</c> from the payload; the signature is Kamereon's business, not ours.</summary>
    private static TimeSpan ReadLifetime(string jwt)
    {
        var parts = jwt.Split('.');
        try
        {
            var claims =
                parts.Length == 3
                    ? JsonSerializer.Deserialize<JwtClaims>(Base64Url.DecodeFromChars(parts[1]), StrictJsonOptions)
                    : null;
            if (claims is not null && claims.ExpiresAt > claims.IssuedAt)
            {
                return TimeSpan.FromSeconds(claims.ExpiresAt - claims.IssuedAt);
            }
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            // Falls through to the failure below.
        }

        throw Failed("Gigya returned a JWT without a usable iat and exp.");
    }

    private static RenaultException Failed(string message) => new(ApiErrorCodes.UpstreamError, message);

    [LoggerMessage(
        Message = "Gigya JWT fetch {Outcome} in {DurationMs} ms: lifetime {LifetimeSeconds} s, HTTP status {HttpStatus}, Gigya error code {GigyaErrorCode} ({GigyaErrorDetails}), error code {ErrorCode}"
    )]
    private static partial void LogFetch(
        ILogger logger,
        LogLevel level,
        string outcome,
        long durationMs,
        long? lifetimeSeconds,
        int? httpStatus,
        int? gigyaErrorCode,
        string? gigyaErrorDetails,
        string? errorCode
    );

    /// <summary>The <c>accounts.getJWT</c> response fields the app reads. Error bodies have no token, success bodies no details.</summary>
    private sealed record GigyaJwtResponse(
        int ErrorCode,
        string? ErrorDetails = null,
        [property: JsonPropertyName("id_token")] string? IdToken = null
    );

    /// <summary>The JWT payload claims the app reads; the rest is Kamereon's business.</summary>
    private sealed record JwtClaims(
        [property: JsonPropertyName("iat")] long IssuedAt,
        [property: JsonPropertyName("exp")] long ExpiresAt
    );

    private sealed record CachedJwt(string Jwt, string LoginToken, long FetchedAt, TimeSpan FreshFor);

    private sealed class FetchOutcome
    {
        public int? HttpStatus { get; set; }
        public int? GigyaErrorCode { get; set; }
        public string? GigyaErrorDetails { get; set; }
        public long? LifetimeSeconds { get; set; }
        public string? ErrorCode { get; set; }
    }
}
