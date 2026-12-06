using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// One CLI process at a time, with a queue bound and a hard timeout. Rules and reasons:
/// src/MyBetterRenault.Api/AGENTS.md, "CLI process rules".
/// </summary>
internal sealed class ProcessCliRunner(IOptions<RenaultOptions> options, CliRunnerLimits limits)
    : ICliProcessRunner, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<CliResult> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        if (!await _gate.WaitAsync(limits.QueueTimeout, cancellationToken))
        {
            throw new RenaultException(
                ApiErrorCodes.Busy, $"Waited longer than {limits.QueueTimeout} for the previous CLI call.");
        }

        try
        {
            return await RunProcessAsync(args, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<CliResult> RunProcessAsync(string[] args, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(CliExecutable.Resolve(options.Value.CliPath, AppContext.BaseDirectory))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // Closed right after start: if the CLI ever prompts (e.g. for a login), it reads EOF and
            // fails fast instead of waiting for the timeout.
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // Python would otherwise encode its pipes with the locale's code page (e.g. cp1252 on Windows).
        startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = startInfo };
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new RenaultException(ApiErrorCodes.CliUnavailable, "Could not start the renault-api CLI.", ex);
        }

        process.StandardInput.Close();
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeout = new CancellationTokenSource(limits.Timeout);
        using var timeoutOrCancelled = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            await process.WaitForExitAsync(timeoutOrCancelled.Token);
            await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(timeoutOrCancelled.Token);
        }
        catch (OperationCanceledException)
        {
            await KillAsync(process);
            cancellationToken.ThrowIfCancellationRequested();
            throw new RenaultException(
                ApiErrorCodes.UpstreamTimeout, $"The CLI did not exit within {limits.Timeout} and was killed.");
        }

        return new CliResult(process.ExitCode, await stdoutTask, await stderrTask, Stopwatch.GetElapsedTime(startedAt));
    }

    private static async Task KillAsync(Process process)
    {
        try
        {
            // The whole tree: the executable may be a launcher (uv's trampoline, a shell wrapper)
            // whose Python child does the work and holds the credential file. Killing only the
            // parent would leave Python running while the next call already starts.
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }

        // Only release the one-at-a-time slot once the process is really gone.
        await process.WaitForExitAsync(CancellationToken.None);
    }
}
