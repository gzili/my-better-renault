using System.Diagnostics;
using System.Text.Json;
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

    private const int MaxLoggedStderrLength = 2048;
    private const int MaxLoggedStdoutLength = 200;

    public Task<HvacStatusAttributes> GetHvacStatusAsync(CancellationToken cancellationToken) =>
        RunAsync(
            "hvac-status",
            temperature: null,
            ["--json", "http", "get", HvacStatusPath],
            ReadAttributes<HvacStatusAttributes>,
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

    private static bool IgnoreStdout(string operation, string stdout) => true;

    private async Task<T> RunAsync<T>(
        string operation,
        int? temperature,
        string[] args,
        Func<string, string, T> readStdout,
        CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        CliResult? result = null;
        string? errorCode = null;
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

            return readStdout(operation, result.Stdout);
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
                (long?)result?.Duration.TotalMilliseconds, result?.ExitCode, errorCode);
        }
    }

    /// <summary>
    /// Exit 0 with output we cannot use is <c>upstream_error</c>: not JSON, a type mismatch (no
    /// lenient converters), or no <c>data.attributes</c> (never a fake 200 "unknown").
    /// </summary>
    private TAttributes ReadAttributes<TAttributes>(string operation, string stdout)
        where TAttributes : class
    {
        KamereonResponse<TAttributes>? response;
        try
        {
            response = JsonSerializer.Deserialize<KamereonResponse<TAttributes>>(stdout);
        }
        catch (JsonException)
        {
            response = null;
        }

        if (response?.Data?.Attributes is { } attributes)
        {
            return attributes;
        }

        // Never log stdout itself; this excerpt is redacted and short.
        LogUnusableOutput(
            logger, operation, stdout.Length, LogRedactor.RedactAndTruncate(stdout, MaxLoggedStdoutLength));
        throw new RenaultException(ApiErrorCodes.UpstreamError, $"renault-api {operation} printed unusable output.");
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "renault-api {Operation} (temperature {Temperature}): {ElapsedMs} ms total, {CliDurationMs} ms in the CLI, exit code {ExitCode}, error code {ErrorCode}")]
    private static partial void LogCliCall(
        ILogger logger, string operation, int? temperature, long elapsedMs, long? cliDurationMs, int? exitCode, string? errorCode);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "renault-api {Operation} failed with exit code {ExitCode} ({ErrorCode}). Redacted stderr: {Stderr}")]
    private static partial void LogCliFailed(ILogger logger, string operation, int exitCode, string errorCode, string stderr);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "renault-api {Operation} exited 0 but printed unusable output ({StdoutLength} characters). Redacted start: {StdoutStart}")]
    private static partial void LogUnusableOutput(ILogger logger, string operation, int stdoutLength, string stdoutStart);
}
