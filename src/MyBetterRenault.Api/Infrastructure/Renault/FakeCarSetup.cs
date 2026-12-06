namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// Development only: points the simulator (tests/FakeRenaultCli) at its state file and resets the
/// car to its defaults, so every launch starts from the same state. Harmless with the real CLI
/// (the real-car launch profile), which never reads either. See ADR 0008.
/// </summary>
internal static class FakeCarSetup
{
    public const string StateFileKey = "FakeCar:StateFile";

    // Read by tests/FakeRenaultCli; child processes inherit our environment.
    private const string StateFileVariable = "FAKE_CLI_STATE_FILE";

    public static void ResetFakeCar(this WebApplicationBuilder builder)
    {
        var configured = builder.Configuration[StateFileKey];
        if (string.IsNullOrEmpty(configured))
        {
            return;
        }

        var stateFile = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, configured));
        if (File.Exists(stateFile))
        {
            File.Delete(stateFile);
        }

        Environment.SetEnvironmentVariable(StateFileVariable, stateFile);
    }
}
