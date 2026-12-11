using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FakeRenaultCli;

/// <summary>
/// Simulator mode: a stateful car behind a strict CLI. Battery status is not state: it always prints
/// the unplugged capture. State lives in a JSON file that the backend
/// deletes on startup (back to the defaults) and that people and agents edit to steer scenarios;
/// it is re-read on every call. Knobs (all optional):
/// <code>
/// {
///   "hvac": "off",               // "on" | "off": what hvac-status reports
///   "pending": null,             // set by commands: { "hvac": "on", "at": "2026-12-06T10:00:15+00:00" }
///   "confirmAfterSeconds": 15,   // delay before a command's change is reported; 0 = immediately
///   "confirmCommands": true,     // false = commands are accepted but the car never changes state
///   "latencyMs": 2800,           // per call, like the real CLI on the Pi; lower it for faster loops.
///                                //   Above the backend's 30 s hard limit it gives upstream_timeout.
///   "failNext": []               // e.g. [{ "exitCode": 1 }]: each call pops one and fails with it
/// }
/// </code>
/// An unreadable or invalid file (bad JSON, unknown knob, bad value) fails the call with exit 2 and
/// the reason on stderr, so a typo never silently runs a different scenario.
/// </summary>
internal static class Simulator
{
    // Exactly what docs/renault-cli-contract.md#commands-used-by-the-app lists; anything else is a
    // backend bug. Deliberately independent of the backend's code, so it can disagree with it.
    private const string HvacStatusPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status";

    private const string BatteryStatusPath =
        "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v2/cars/{vin}/battery-status";

    // The app's temperature range (docs/renault-cli-contract.md); the backend validates it first,
    // so reaching the fake with anything else is a backend bug.
    private const int MinTemperature = 18;
    private const int MaxTemperature = 25;

    private const int InvalidUsageExitCode = 2;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
    };

    private enum Operation
    {
        HvacStatus,
        BatteryStatus,
        HvacStart,
        HvacStop,
    }

    public static async Task<int> RunAsync(string[] args, string stateFile)
    {
        // Read the latency first, then sleep, then re-read: edits made during the sleep count.
        if (!TryLoad(stateFile, out var state, out var error))
        {
            return await FailAsync(error);
        }

        await Task.Delay(state.LatencyMs);
        if (!TryLoad(stateFile, out state, out error))
        {
            return await FailAsync(error);
        }

        if (!TryParse(args, out var operation))
        {
            return await FailAsync(
                $"FakeRenaultCli: arguments outside the CLI contract (docs/renault-cli-contract.md): {string.Join(' ', args)}");
        }

        var now = DateTimeOffset.UtcNow;
        if (state.Pending is { } pending && pending.At <= now)
        {
            state = state with { Hvac = pending.Hvac, Pending = null };
        }

        if (state.FailNext.Count > 0)
        {
            var failure = state.FailNext[0];
            Save(stateFile, state with { FailNext = state.FailNext.Skip(1).ToList() });
            await Console.Error.WriteLineAsync(
                $"FakeRenaultCli: simulated failure (failNext) with exit code {failure.ExitCode}.");
            return failure.ExitCode;
        }

        switch (operation)
        {
            case Operation.HvacStatus:
                Save(stateFile, state);
                await Console.Out.WriteAsync(ReadFixture($"kamereon/hvac-status.{state.Hvac}.json"));
                break;
            case Operation.BatteryStatus:
                Save(stateFile, state);
                await Console.Out.WriteAsync(ReadFixture("kamereon/battery-status.unplugged.json"));
                break;
            case Operation.HvacStart or Operation.HvacStop:
                var target = operation == Operation.HvacStart ? "on" : "off";
                if (state.ConfirmCommands)
                {
                    state = state.ConfirmAfterSeconds == 0
                        ? state with { Hvac = target, Pending = null }
                        : state with { Pending = new PendingChange(target, now.AddSeconds(state.ConfirmAfterSeconds)) };
                }

                Save(stateFile, state);
                await Console.Out.WriteLineAsync("{}");
                break;
        }

        return 0;
    }

    private static bool TryParse(string[] args, out Operation operation)
    {
        operation = default;
        switch (args)
        {
            case ["--json", "http", "get", HvacStatusPath]:
                operation = Operation.HvacStatus;
                return true;
            case ["--json", "http", "get", BatteryStatusPath]:
                operation = Operation.BatteryStatus;
                return true;
            case ["--json", "hvac", "start", "--temperature", var temperature]
                when int.TryParse(temperature, NumberStyles.None, CultureInfo.InvariantCulture, out var degrees)
                    && degrees is >= MinTemperature and <= MaxTemperature:
                operation = Operation.HvacStart;
                return true;
            case ["--json", "hvac", "cancel"]:
                operation = Operation.HvacStop;
                return true;
            default:
                return false;
        }
    }

    private static bool TryLoad(string stateFile, out CarState state, out string error)
    {
        state = new CarState();
        error = "";
        string json;
        try
        {
            json = File.ReadAllText(stateFile);
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (IOException ex)
        {
            error = $"FakeRenaultCli: cannot read the state file {stateFile}: {ex.Message}";
            return false;
        }

        try
        {
            state = JsonSerializer.Deserialize<CarState>(json, JsonOptions)
                ?? throw new JsonException("The state is null.");
        }
        catch (JsonException ex)
        {
            error = $"FakeRenaultCli: invalid state file {stateFile}: {ex.Message}";
            return false;
        }

        var problem = state.Validate();
        if (problem is not null)
        {
            error = $"FakeRenaultCli: invalid state file {stateFile}: {problem}";
            return false;
        }

        return true;
    }

    // Write-then-rename, so a reader (or an editor) never sees half a file.
    private static void Save(string stateFile, CarState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(stateFile))!);
        var temporary = stateFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state, JsonOptions));
        File.Move(temporary, stateFile, overwrite: true);
    }

    private static string ReadFixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

    private static async Task<int> FailAsync(string message)
    {
        await Console.Error.WriteLineAsync(message);
        return InvalidUsageExitCode;
    }

    private sealed record CarState
    {
        public string Hvac { get; init; } = "off";

        public PendingChange? Pending { get; init; }

        public int ConfirmAfterSeconds { get; init; } = 15;

        public bool ConfirmCommands { get; init; } = true;

        public int LatencyMs { get; init; } = 2800;

        public List<SimulatedFailure> FailNext { get; init; } = [];

        public string? Validate() =>
            !IsHvacValue(Hvac) ? $"\"hvac\" must be \"on\" or \"off\", not \"{Hvac}\"."
            : Pending is not null && !IsHvacValue(Pending.Hvac) ? "\"pending.hvac\" must be \"on\" or \"off\"."
            : ConfirmAfterSeconds < 0 ? "\"confirmAfterSeconds\" must not be negative."
            : LatencyMs < 0 ? "\"latencyMs\" must not be negative."
            : FailNext.Any(failure => failure.ExitCode == 0) ? "a \"failNext\" exitCode must not be 0."
            : null;

        private static bool IsHvacValue(string value) => value is "on" or "off";
    }

    private sealed record PendingChange(string Hvac, DateTimeOffset At);

    private sealed record SimulatedFailure(int ExitCode);
}
