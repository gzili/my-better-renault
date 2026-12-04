using System.Diagnostics;
using System.Globalization;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Configures tests/FakeRenaultCli (built next to the test assembly via a ProjectReference) through
/// process environment variables, which the child process inherits. Only safe in the serial
/// <see cref="SerialProcessTests"/> collection. Disposing clears the variables and the temp files.
/// </summary>
internal sealed class FakeCli : IDisposable
{
    private static readonly string[] Variables =
    [
        "FAKE_CLI_STDOUT_FILE", "FAKE_CLI_STDERR_FILE", "FAKE_CLI_DELAY_MS", "FAKE_CLI_EXIT_CODE",
        "FAKE_CLI_ARGS_FILE", "FAKE_CLI_PID_FILE",
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("fake-renault-cli-").FullName;

    public FakeCli()
    {
        Path = System.IO.Path.Combine(
            AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "FakeRenaultCli.exe" : "FakeRenaultCli");
        if (!File.Exists(Path))
        {
            throw new InvalidOperationException(
                $"FakeRenaultCli not found at '{Path}'. It is copied there by the ProjectReference in the test csproj.");
        }

        ClearVariables();
        ArgsFile = System.IO.Path.Combine(_directory, "args.txt");
        PidFile = System.IO.Path.Combine(_directory, "pid.txt");
        Environment.SetEnvironmentVariable("FAKE_CLI_ARGS_FILE", ArgsFile);
        Environment.SetEnvironmentVariable("FAKE_CLI_PID_FILE", PidFile);
    }

    public string Path { get; }

    public string ArgsFile { get; }

    public string PidFile { get; }

    public FakeCli WithStdout(string content) => WithFile("FAKE_CLI_STDOUT_FILE", "stdout.txt", content);

    public FakeCli WithStderr(string content) => WithFile("FAKE_CLI_STDERR_FILE", "stderr.txt", content);

    public FakeCli WithExitCode(int exitCode) =>
        WithVariable("FAKE_CLI_EXIT_CODE", exitCode.ToString(CultureInfo.InvariantCulture));

    public FakeCli WithDelay(TimeSpan delay) =>
        WithVariable("FAKE_CLI_DELAY_MS", ((int)delay.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));

    /// <summary>Waits until the fake has started and written its PID.</summary>
    public async Task<int> WaitForPidAsync()
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(15))
        {
            if (File.Exists(PidFile)
                && int.TryParse(await ReadSharedAsync(PidFile), CultureInfo.InvariantCulture, out var pid))
            {
                return pid;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("FakeRenaultCli did not start within 15 s.");
    }

    public static bool HasExited(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true; // No such process.
        }
    }

    public void Dispose()
    {
        ClearVariables();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A just-killed process may still hold a handle on Windows; the OS cleans temp later.
        }
    }

    private static async Task<string> ReadSharedAsync(string path)
    {
        try
        {
            return await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        }
        catch (IOException)
        {
            return ""; // Still being written.
        }
    }

    private static void ClearVariables()
    {
        foreach (var variable in Variables)
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    private FakeCli WithFile(string variable, string fileName, string content)
    {
        var path = System.IO.Path.Combine(_directory, fileName);
        File.WriteAllText(path, content);
        return WithVariable(variable, path);
    }

    private FakeCli WithVariable(string variable, string value)
    {
        Environment.SetEnvironmentVariable(variable, value);
        return this;
    }
}

/// <summary>Runner tests set process-wide environment variables and measure time: run them alone.</summary>
[CollectionDefinition(nameof(SerialProcessTests), DisableParallelization = true)]
public sealed class SerialProcessTests;
