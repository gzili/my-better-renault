using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// <see cref="IRenaultClient"/> over the renault-api CLI: builds arguments, classifies failures,
/// checks the Kamereon envelope, and writes the one log line per CLI call.
/// </summary>
internal sealed partial class CliRenaultClient(ICliProcessRunner runner, ILogger<CliRenaultClient> logger)
    : IRenaultClient
{
    // One constant per endpoint: Renault's API versions differ per endpoint. The CLI substitutes
    // the placeholders from its own config (docs/renault-cli-contract.md#commands-used-by-the-app).
    internal const string HvacStatusPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status";

    internal const string BatteryStatusPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v2/cars/{vin}/battery-status";

    private const int MaxLoggedStderrLength = 2048;
    private const int MaxLoggedStdoutLength = 200;

    public Task<HvacStatusAttributes> GetHvacStatusAsync(CancellationToken cancellationToken) =>
        RunAsync(
            "hvac-status",
            temperature: null,
            ["--json", "http", "get", HvacStatusPath],
            ReadAttributes<HvacStatusAttributes>,
            cancellationToken);

    public Task<BatteryStatusAttributes> GetBatteryStatusAsync(CancellationToken cancellationToken) =>
        RunAsync(
            "battery-status",
            temperature: null,
            ["--json", "http", "get", BatteryStatusPath],
            ReadAttributes<BatteryStatusAttributes>,
            cancellationToken);

    // Command stdout is ignored: it is "{}" and exit 0 is the contract.
    public Task StartHvacAsync(int temperature) =>
        RunAsync(
            "hvac-start",
            temperature,
            ["--json", "hvac", "start", "--temperature", temperature.ToString()],
            IgnoreStdout,
            CancellationToken.None);

    public Task StopHvacAsync() =>
        RunAsync("hvac-stop", temperature: null, ["--json", "hvac", "cancel"], IgnoreStdout, CancellationToken.None);

    private static (bool Value, string? LoggedAttributes) IgnoreStdout(string operation, string stdout) => (true, null);

    private async Task<T> RunAsync<T>(
        string operation,
        int? temperature,
        string[] args,
        Func<string, string, (T Value, string? LoggedAttributes)> readStdout,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        CliResult? result = null;
        string? errorCode = null;
        string? attributes = null;
        try
        {
            result = await runner.RunAsync(args, cancellationToken);
            if (result.ExitCode != 0)
            {
                errorCode = CliErrorClassifier.Classify(result.ExitCode, result.Stderr);
                LogCliFailed(
                    logger, operation, result.ExitCode, errorCode,
                    LogRedactor.RedactAndTruncate(result.Stderr, MaxLoggedStderrLength));
                throw new RenaultException(errorCode, $"renault-api {operation} exited with code {result.ExitCode}.");
            }

            (var value, attributes) = readStdout(operation, result.Stdout);
            return value;
        }
        catch (RenaultException ex)
        {
            errorCode = ex.Code;
            throw;
        }
        finally
        {
            var elapsedMs = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
            LogCliCall(
                logger, operation, temperature, elapsedMs,
                (long?)result?.Duration.TotalMilliseconds, result?.ExitCode, errorCode, attributes);
        }
    }

    /// <summary>
    /// Exit 0 with output we cannot use is <c>upstream_error</c>: not JSON, a type mismatch (no
    /// lenient converters), or no <c>data.attributes</c> (never a fake 200 "unknown").
    /// </summary>
    /// <remarks>
    /// The attributes are logged as Renault sent them, fields the DTO doesn't map included, so the
    /// logs show what the car reported on every poll. Only the attributes: the envelope holds the VIN.
    /// </remarks>
    private (TAttributes Value, string? LoggedAttributes) ReadAttributes<TAttributes>(string operation, string stdout)
        where TAttributes : class
    {
        JsonObject? raw = null;
        TAttributes? attributes = null;
        try
        {
            raw = JsonSerializer.Deserialize<KamereonResponse<JsonObject>>(stdout)?.Data?.Attributes;
            attributes = raw?.Deserialize<TAttributes>();
        }
        catch (JsonException)
        {
            // Unusable; handled below.
        }

        if (raw is not null && attributes is not null)
        {
            return (attributes, LogRedactor.Redact(raw.ToJsonString()));
        }

        // Never log stdout itself (the envelope holds the VIN); this excerpt is redacted and short.
        LogUnusableOutput(
            logger, operation, stdout.Length, LogRedactor.RedactAndTruncate(stdout, MaxLoggedStdoutLength));
        throw new RenaultException(ApiErrorCodes.UpstreamError, $"renault-api {operation} printed unusable output.");
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "renault-api {Operation} (temperature {Temperature}): {ElapsedMs} ms total, {CliDurationMs} ms in the CLI, exit code {ExitCode}, error code {ErrorCode}, attributes {Attributes}")]
    private static partial void LogCliCall(
        ILogger logger, string operation, int? temperature, long elapsedMs, long? cliDurationMs, int? exitCode, string? errorCode, string? attributes);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "renault-api {Operation} failed with exit code {ExitCode} ({ErrorCode}). Redacted stderr: {Stderr}")]
    private static partial void LogCliFailed(ILogger logger, string operation, int exitCode, string errorCode, string stderr);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "renault-api {Operation} exited 0 but printed unusable output ({StdoutLength} characters). Redacted start: {StdoutStart}")]
    private static partial void LogUnusableOutput(ILogger logger, string operation, int stdoutLength, string stdoutStart);
}
