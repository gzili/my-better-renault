using System.Globalization;

namespace FakeRenaultCli;

/// <summary>Replay mode: the FAKE_CLI_* variables documented in Program.cs.</summary>
internal static class Replay
{
    public static async Task<int> RunAsync(string[] args)
    {
        var pidFile = Environment.GetEnvironmentVariable("FAKE_CLI_PID_FILE");
        if (!string.IsNullOrEmpty(pidFile))
        {
            await File.WriteAllTextAsync(pidFile, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        }

        var argsFile = Environment.GetEnvironmentVariable("FAKE_CLI_ARGS_FILE");
        if (!string.IsNullOrEmpty(argsFile))
        {
            await File.WriteAllLinesAsync(argsFile, args);
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("FAKE_CLI_DELAY_MS"), out var delayMs) && delayMs > 0)
        {
            await Task.Delay(delayMs);
        }

        var stdoutFile = Environment.GetEnvironmentVariable("FAKE_CLI_STDOUT_FILE");
        if (!string.IsNullOrEmpty(stdoutFile))
        {
            await Console.Out.WriteAsync(await File.ReadAllTextAsync(stdoutFile));
        }

        var stderrFile = Environment.GetEnvironmentVariable("FAKE_CLI_STDERR_FILE");
        if (!string.IsNullOrEmpty(stderrFile))
        {
            await Console.Error.WriteAsync(await File.ReadAllTextAsync(stderrFile));
        }

        return int.TryParse(Environment.GetEnvironmentVariable("FAKE_CLI_EXIT_CODE"), out var exitCode) ? exitCode : 0;
    }
}
