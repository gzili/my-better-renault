// Impersonates the renault-api CLI for process-runner tests. Never talks to Renault.
//
// Behaviour is driven by environment variables so each test can configure its own process:
//   FAKE_CLI_STDOUT_FILE  file whose content is written to stdout
//   FAKE_CLI_STDERR_FILE  file whose content is written to stderr
//   FAKE_CLI_DELAY_MS     sleep before writing output (timeouts, queueing, cancellation)
//   FAKE_CLI_EXIT_CODE    process exit code (default 0)
//   FAKE_CLI_ARGS_FILE    if set, the received arguments are written there, one per line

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
