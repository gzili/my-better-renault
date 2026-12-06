// Impersonates the renault-api CLI. Never talks to Renault. Two modes, chosen per process:
//
// REPLAY MODE (process-runner tests): selected when any FAKE_CLI_* variable below is set. Prints
// what it is told to and accepts any arguments.
//   FAKE_CLI_STDOUT_FILE  file whose content is written to stdout
//   FAKE_CLI_STDERR_FILE  file whose content is written to stderr
//   FAKE_CLI_DELAY_MS     sleep before writing output (timeouts, queueing, cancellation)
//   FAKE_CLI_EXIT_CODE    process exit code (default 0)
//   FAKE_CLI_ARGS_FILE    if set, the received arguments are written there, one per line
//   FAKE_CLI_PID_FILE     if set, the process ID is written there first (lets kill tests check
//                         that a timed-out process really exited)
//
// SIMULATOR MODE (the backend in Development): selected by FAKE_CLI_STATE_FILE, which the backend
// sets from FakeCar:StateFile. A stateful car; see Simulator.cs for the state file's knobs.

using FakeRenaultCli;

string[] replayVariables =
[
    "FAKE_CLI_STDOUT_FILE", "FAKE_CLI_STDERR_FILE", "FAKE_CLI_DELAY_MS", "FAKE_CLI_EXIT_CODE",
    "FAKE_CLI_ARGS_FILE", "FAKE_CLI_PID_FILE",
];

if (replayVariables.Any(variable => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable))))
{
    return await Replay.RunAsync(args);
}

var stateFile = Environment.GetEnvironmentVariable("FAKE_CLI_STATE_FILE");
if (!string.IsNullOrEmpty(stateFile))
{
    return await Simulator.RunAsync(args, stateFile);
}

await Console.Error.WriteLineAsync(
    "FakeRenaultCli: not configured. Set FAKE_CLI_STATE_FILE (simulator) or a FAKE_CLI_* replay variable.");
return 2;
