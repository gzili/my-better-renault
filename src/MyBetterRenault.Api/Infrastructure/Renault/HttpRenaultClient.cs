using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// <see cref="IRenaultClient"/> over Kamereon's HTTP API (ADR 0009): builds the requests, retries
/// once with a fresh JWT when Kamereon rejects one, queues commands, bounds every operation by one
/// timeout, and writes the one log line per operation. Spec: HttpRenaultClientTests.
/// </summary>
/// <remarks>
/// Status reads run concurrently and cancel with the caller. Commands wait in one queue and
/// ignore the caller (they take no token): a half-sent command is the worst outcome. No failure but
/// the JWT rejection is retried: a request with a rejected JWT was never carried out, any other might
/// have been. Never log URLs or headers: they hold the account ID, VIN, API key and JWT.
/// </remarks>
internal sealed partial class HttpRenaultClient(
    IHttpClientFactory httpClientFactory,
    CredentialFile credentialFile,
    IGigyaJwtSource jwtSource,
    RenaultLimits limits,
    TimeProvider timeProvider,
    ILogger<HttpRenaultClient> logger
) : IRenaultClient, IDisposable
{
    public const string HttpClientName = "Kamereon";

    // One constant per endpoint: Renault's API versions differ per endpoint.
    private const string HvacStatusPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status";

    private const string BatteryStatusPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v2/cars/{vin}/battery-status";

    // Stop is the "stop" action on this endpoint: what renault-api 0.6.3 sends for model R5E1VE
    // (kca-stop mode), hard-coded because there is one car.
    private const string HvacStartPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/actions/hvac-start";

    private const string SocLevelsPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kcm/v1/vehicles/{vin}/ev/soc-levels";

    private const string JsonApiMediaType = "application/vnd.api+json";
    private const int MaxLoggedBodyLength = 2048;

    private readonly SemaphoreSlim _commandQueue = new(1, 1);

    public async Task<HvacStatusAttributes> GetHvacStatusAsync(CancellationToken cancellationToken) =>
        (await ReadAsync<KamereonResponse<HvacStatusAttributes>>("hvac-status", HvacStatusPath, cancellationToken))
            .Data
            .Attributes;

    public async Task<BatteryStatusAttributes> GetBatteryStatusAsync(CancellationToken cancellationToken) =>
        (
            await ReadAsync<KamereonResponse<BatteryStatusAttributes>>(
                "battery-status",
                BatteryStatusPath,
                cancellationToken
            )
        )
            .Data
            .Attributes;

    public Task<KamereonSocLevelsResponse> GetBatteryLevelsAsync(CancellationToken cancellationToken) =>
        ReadAsync<KamereonSocLevelsResponse>("soc-levels", SocLevelsPath, cancellationToken);

    public Task StartHvacAsync(int temperature) =>
        CommandAsync("hvac-start", HvacStartPath, KamereonHvacStartRequest.Start(temperature));

    public Task StopHvacAsync() => CommandAsync("hvac-stop", HvacStartPath, KamereonHvacStartRequest.Stop());

    public Task SetBatteryLevelsAsync(int reserveLevel, int chargeLimit) =>
        CommandAsync("soc-levels-set", SocLevelsPath, KamereonSocLevelsRequest.Create(reserveLevel, chargeLimit));

    public void Dispose() => _commandQueue.Dispose();

    private Task<T> ReadAsync<T>(string operation, string path, CancellationToken cancellationToken)
        where T : class =>
        ExecuteAsync(
            operation,
            HttpMethod.Get,
            path,
            requestBody: null,
            body => Deserialize<T>(operation, body),
            cancellationToken
        );

    // A command's 2xx is success; its body is logged, not parsed: an odd body must never turn an
    // accepted command into an error the user retries.
    private Task<bool> CommandAsync(string operation, string path, string requestBody) =>
        ExecuteAsync(operation, HttpMethod.Post, path, requestBody, _ => true, CancellationToken.None);

    private static T Deserialize<T>(string operation, string body)
        where T : class
    {
        try
        {
            // Strict options don't cover the root: a body of JSON null deserializes to null.
            return JsonSerializer.Deserialize<T>(body, KamereonJson.Options)
                ?? throw new JsonException("The body is JSON null.");
        }
        catch (JsonException ex)
        {
            throw new RenaultException(
                ApiErrorCodes.UnexpectedResponse,
                $"Renault {operation} returned a body that breaks the contract: {ex.Message}",
                ex
            );
        }
    }

    private async Task<T> ExecuteAsync<T>(
        string operation,
        HttpMethod method,
        string path,
        string? requestBody,
        Func<string, T> readSuccess,
        CancellationToken cancellationToken
    )
    {
        var startedAt = timeProvider.GetTimestamp();
        var log = new OperationLog();
        var isCommand = requestBody is not null;
        var hasTurn = false;
        try
        {
            if (isCommand)
            {
                hasTurn = await _commandQueue.WaitAsync(limits.CommandQueueTimeout, CancellationToken.None);
                if (!hasTurn)
                {
                    throw new RenaultException(
                        ApiErrorCodes.Busy,
                        $"Renault {operation} waited too long in the command queue."
                    );
                }
            }

            using var timeout = new CancellationTokenSource(limits.OperationTimeout, timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            try
            {
                return await SendWithRetryAsync(operation, method, path, requestBody, readSuccess, log, linked.Token);
            }
            catch (OperationCanceledException)
                when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new RenaultException(ApiErrorCodes.UpstreamTimeout, $"Renault {operation} ran out of time.");
            }
        }
        catch (RenaultException ex)
        {
            log.ErrorCode = ex.Code;
            log.Reason = LogRedactor.Redact(ex.Message);
            throw;
        }
        finally
        {
            if (hasTurn)
            {
                _commandQueue.Release();
            }

            var elapsedMs = (long)timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
            var loggedRequestBody = requestBody is null ? null : LogRedactor.Redact(requestBody);
            LogOperation(
                logger,
                log.ErrorCode is null ? LogLevel.Information : LogLevel.Warning,
                operation,
                elapsedMs,
                log.JwtMs,
                log.KamereonMs,
                log.Attempts,
                log.HttpStatus,
                log.RenaultErrorCode,
                log.ErrorCode,
                log.Reason,
                loggedRequestBody,
                log.Response
            );
        }
    }

    private async Task<T> SendWithRetryAsync<T>(
        string operation,
        HttpMethod method,
        string path,
        string? requestBody,
        Func<string, T> readSuccess,
        OperationLog log,
        CancellationToken cancellationToken
    )
    {
        var credentials = credentialFile.Read();
        var uri = BuildUri(credentials, path);
        while (true)
        {
            var jwtStartedAt = timeProvider.GetTimestamp();
            var jwt = await jwtSource.GetAsync(cancellationToken);
            log.JwtMs += (long)timeProvider.GetElapsedTime(jwtStartedAt).TotalMilliseconds;

            log.Attempts++;
            var requestStartedAt = timeProvider.GetTimestamp();
            var (status, body) = await SendAsync(
                operation,
                method,
                uri,
                requestBody,
                credentials,
                jwt,
                cancellationToken
            );
            log.KamereonMs += (long)timeProvider.GetElapsedTime(requestStartedAt).TotalMilliseconds;
            log.HttpStatus = status;

            var loggedBody = LogRedactor.RedactAndTruncate(body, MaxLoggedBodyLength);
            if (status is >= 200 and < 300)
            {
                // Before reading: a body that breaks the contract must be in the log.
                log.Response = loggedBody;
                return readSuccess(body);
            }

            var error = RenaultErrorClassifier.Classify(status, body);
            log.RenaultErrorCode = error.RenaultErrorCode;
            if (error.RetryWithFreshJwt && log.Attempts == 1)
            {
                // Its own line: the operation line only has room for the last response.
                LogRejectedJwt(logger, operation, status, error.RenaultErrorCode, loggedBody);
                jwtSource.Invalidate(jwt);
                continue;
            }

            log.Response = loggedBody;
            throw new RenaultException(
                error.ApiErrorCode,
                $"Renault {operation} failed with HTTP {status} ({error.RenaultErrorCode ?? "no Kamereon error code"})."
            );
        }
    }

    [SuppressMessage("Reliability", "CA2000", Justification = "The request owns and disposes its content.")]
    private async Task<(int Status, string Body)> SendAsync(
        string operation,
        HttpMethod method,
        Uri uri,
        string? requestBody,
        RenaultCredentials credentials,
        string jwt,
        CancellationToken cancellationToken
    )
    {
        // renault-api sends the JSON:API content type on every request, reads included.
        HttpContent content = requestBody is null
            ? new ByteArrayContent([])
            : new StringContent(requestBody, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        request.Headers.Add("apikey", credentials.KamereonApiKey);
        request.Headers.Add("x-gigya-id_token", jwt);

        try
        {
            using var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, cancellationToken);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (HttpRequestException ex)
        {
            // Not the exception itself: its message can name the host.
            throw new RenaultException(
                ApiErrorCodes.UpstreamError,
                $"Renault {operation} failed to connect ({ex.HttpRequestError})."
            );
        }
    }

    private static Uri BuildUri(RenaultCredentials credentials, string path)
    {
        var resolved = path.Replace(
                "{account_id}",
                Uri.EscapeDataString(credentials.AccountId),
                StringComparison.Ordinal
            )
            .Replace("{vin}", Uri.EscapeDataString(credentials.Vin), StringComparison.Ordinal);
        return new Uri($"{credentials.KamereonRootUrl}{resolved}?country={Uri.EscapeDataString(credentials.Country)}");
    }

    [LoggerMessage(
        Message = "Renault {Operation}: {ElapsedMs} ms total, {JwtMs} ms for the JWT, {KamereonMs} ms in Kamereon, {Attempts} attempts, HTTP status {HttpStatus}, Renault error code {RenaultErrorCode}, error code {ErrorCode}, reason {Reason}, request {RequestBody}, response {Response}"
    )]
    private static partial void LogOperation(
        ILogger logger,
        LogLevel level,
        string operation,
        long elapsedMs,
        long jwtMs,
        long kamereonMs,
        int attempts,
        int? httpStatus,
        string? renaultErrorCode,
        string? errorCode,
        string? reason,
        string? requestBody,
        string? response
    );

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Renault {Operation} retries with a fresh JWT after HTTP status {HttpStatus} (Renault error code {RenaultErrorCode}). Redacted body: {Body}"
    )]
    private static partial void LogRejectedJwt(
        ILogger logger,
        string operation,
        int httpStatus,
        string? renaultErrorCode,
        string body
    );

    private sealed class OperationLog
    {
        public long JwtMs { get; set; }
        public long KamereonMs { get; set; }
        public int Attempts { get; set; }
        public int? HttpStatus { get; set; }
        public string? RenaultErrorCode { get; set; }
        public string? ErrorCode { get; set; }
        public string? Reason { get; set; }
        public string? Response { get; set; }
    }
}
