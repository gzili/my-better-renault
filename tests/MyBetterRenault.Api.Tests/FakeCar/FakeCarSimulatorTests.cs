using System.Diagnostics;
using System.Text;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.FakeCar;

/// <summary>
/// The simulator mode of tests/FakeRenaultCli, which the backend runs against in Development.
/// Each test starts the fake directly with its own environment, so no process-wide variables are
/// involved and the tests can run in parallel with the others.
/// </summary>
public sealed class FakeCarSimulatorTests : IDisposable
{
    private static readonly string[] HvacStatusArgs = ["--json", "http", "get", CliRenaultClient.HvacStatusPath];
    private static readonly string[] BatteryStatusArgs = ["--json", "http", "get", CliRenaultClient.BatteryStatusPath];
    private static readonly string[] HvacStartArgs = ["--json", "hvac", "start", "--temperature", "21"];
    private static readonly string[] HvacStopArgs = ["--json", "hvac", "cancel"];

    private readonly string _directory = Directory.CreateTempSubdirectory("fake-car-").FullName;

    private string StateFile => Path.Combine(_directory, "state.json");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Without_a_state_file_the_car_reports_hvac_off()
    {
        // Without a state file the default (realistic) latency applies; fine for one call.
        var result = await RunAsync(HvacStatusArgs);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), result.Stdout);
    }

    [Fact]
    public async Task Battery_status_prints_the_unplugged_capture_whatever_the_hvac_state()
    {
        WriteState("""{ "hvac": "on", "latencyMs": 0 }""");

        var result = await RunAsync(BatteryStatusArgs);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(Fixtures.Read("kamereon/battery-status.unplugged.json"), result.Stdout);
    }

    [Fact]
    public async Task Queued_failures_apply_to_battery_status_too()
    {
        WriteState("""{ "latencyMs": 0, "failNext": [{ "exitCode": 1 }] }""");

        var first = await RunAsync(BatteryStatusArgs);
        var second = await RunAsync(BatteryStatusArgs);

        Assert.Equal(1, first.ExitCode);
        Assert.Equal(0, second.ExitCode);
    }

    [Fact]
    public async Task Start_is_accepted_and_turns_hvac_on_after_the_confirmation_delay()
    {
        WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 2 }""");

        var start = await RunAsync(HvacStartArgs);
        var before = await RunAsync(HvacStatusArgs);
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        var after = await RunAsync(HvacStatusArgs);

        Assert.Equal(0, start.ExitCode);
        Assert.Equal("{}", start.Stdout.Trim());
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), before.Stdout);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.on.json"), after.Stdout);
    }

    [Fact]
    public async Task Cancel_turns_hvac_off()
    {
        WriteState("""{ "hvac": "on", "latencyMs": 0, "confirmAfterSeconds": 0 }""");

        var stop = await RunAsync(HvacStopArgs);
        var status = await RunAsync(HvacStatusArgs);

        Assert.Equal(0, stop.ExitCode);
        Assert.Equal("{}", stop.Stdout.Trim());
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), status.Stdout);
    }

    [Fact]
    public async Task A_car_that_ignores_commands_accepts_them_but_never_changes_state()
    {
        WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0, "confirmCommands": false }""");

        var start = await RunAsync(HvacStartArgs);
        var status = await RunAsync(HvacStatusArgs);

        Assert.Equal(0, start.ExitCode);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), status.Stdout);
    }

    [Fact]
    public async Task Queued_failures_fail_the_next_calls_in_order_then_calls_succeed_again()
    {
        WriteState("""{ "latencyMs": 0, "failNext": [{ "exitCode": 1 }, { "exitCode": 3 }] }""");

        var first = await RunAsync(HvacStatusArgs);
        var second = await RunAsync(HvacStatusArgs);
        var third = await RunAsync(HvacStatusArgs);

        Assert.Equal(1, first.ExitCode);
        Assert.Equal(3, second.ExitCode);
        Assert.NotEmpty(first.Stderr);
        Assert.Equal(0, third.ExitCode);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), third.Stdout);
    }

    [Fact]
    public async Task Each_call_takes_at_least_the_configured_latency()
    {
        WriteState("""{ "latencyMs": 500 }""");
        var elapsed = Stopwatch.StartNew();

        var result = await RunAsync(HvacStatusArgs);

        Assert.Equal(0, result.ExitCode);
        Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(500), $"Took {elapsed.Elapsed}.");
    }

    [Theory]
    [InlineData("""{ "hvac": """)]
    [InlineData("""{ "latencyMs": 0, "unknownKnob": true }""")]
    [InlineData("""{ "latencyMs": 0, "hvac": "warm" }""")]
    [InlineData("""{ "latencyMs": 0, "failNext": [{ "exitCode": 0 }] }""")]
    public async Task An_invalid_state_file_fails_loudly(string state)
    {
        WriteState(state);

        var result = await RunAsync(HvacStatusArgs);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains(StateFile, result.Stderr, StringComparison.Ordinal);
        Assert.Empty(result.Stdout);
    }

    [Theory]
    [InlineData("--json", "status")]
    [InlineData("hvac", "cancel")]
    [InlineData("--json", "--log", "hvac", "cancel")]
    [InlineData("--json", "hvac", "cancel", "--log")]
    [InlineData("--json", "hvac", "start")]
    [InlineData("--json", "hvac", "start", "--temperature", "17")]
    [InlineData("--json", "hvac", "start", "--temperature", "26")]
    [InlineData("--json", "hvac", "start", "--temperature", "21.5")]
    [InlineData("--json", "charge", "start")]
    [InlineData("--json", "http", "post", "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/actions/hvac-start")]
    [InlineData("--json", "http", "get", "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/location")]
    [InlineData("--json", "http", "get", "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/battery-status")]
    public async Task Arguments_outside_the_cli_contract_are_rejected_without_changing_state(params string[] args)
    {
        WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");

        var result = await RunAsync(args);
        var status = await RunAsync(HvacStatusArgs);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("contract", result.Stderr, StringComparison.Ordinal);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), status.Stdout);
    }

    [Fact]
    public async Task Without_replay_variables_or_a_state_file_the_fake_refuses_to_run()
    {
        var result = await RunAsync(HvacStatusArgs, stateFile: null);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("FAKE_CLI_STATE_FILE", result.Stderr, StringComparison.Ordinal);
    }

    private void WriteState(string json) => File.WriteAllText(StateFile, json);

    private Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(string[] args) => RunAsync(args, StateFile);

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(string[] args, string? stateFile)
    {
        var startInfo = new ProcessStartInfo(FakeCli.ExecutablePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // The runner tests set replay variables process-wide; they must not leak into this child.
        foreach (var variable in FakeCli.ReplayVariables)
        {
            startInfo.Environment.Remove(variable);
        }

        startInfo.Environment.Remove(FakeCli.StateFileVariable);
        if (stateFile is not null)
        {
            startInfo.Environment[FakeCli.StateFileVariable] = stateFile;
        }

        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = Process.Start(startInfo)!;
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await stdout, await stderr);
    }
}
