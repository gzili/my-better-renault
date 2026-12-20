namespace FakeRenault;

/// <summary>
/// The simulated car and its scenario knobs, kept in the state file (<c>.fake-car/state.json</c>,
/// gitignored). The simulator deletes the file when it starts (back to the defaults) and re-reads it
/// on every request: edit it by hand to steer a scenario. All knobs are optional:
/// <code>
/// {
///   "hvac": "off",               // "on" | "off": what hvac-status reports
///   "pending": null,             // set by commands: { "hvac": "on", "at": "2026-12-06T10:00:15+00:00" }
///   "hvacChangedAt": null,       // set when a command takes effect; hvac-status reports it as
///                                //   lastUpdateTime (null = the capture's own timestamp)
///   "levels": null,              // { "socMin": 20, "socTarget": 90, "changedAt": "2026-12-06T10:00:15+00:00" }:
///                                //   what soc-levels reports. Set when a command takes effect, or by hand
///                                //   to act as the official app (null = the capture)
///   "pendingLevels": null,       // set by commands: { "socMin": 20, "socTarget": 90, "at": "…" }
///   "confirmAfterSeconds": 15,   // delay before a command's change is reported; 0 = immediately
///   "confirmCommands": true,     // false = commands are accepted but the car never changes state
///   "latencyMs": 500,            // per request, between Kamereon's ~0.2 s (reused connection) and
///                                //   ~0.5–0.9 s (new connection) measured from the Pi.
///                                //   0 for fast loops; above the backend's 30 s operation timeout it
///                                //   gives upstream_timeout.
///   "jwtLifetimeSeconds": 900,   // exp − iat of the JWTs the Gigya fetch issues (900 like real Gigya).
///                                //   Lower it to see expiry, the re-fetch and the 401 retry.
///   "charge": null,              // battery-status's charge fields, see below (null = the unplugged capture)
///   "failNext": []               // queued failures, see below
/// }
/// </code>
/// <c>charge</c> patches its values over the unplugged capture's; any code, so codes the app doesn't
/// map can be served too, and a null remaining time. Only unplugged and charge ended are captured
/// from our car; the codes are in docs/renault-contract.md#charge-state.
/// <code>
/// { "plugStatus": 1, "chargingStatus": 1.0, "chargingRemainingTime": 85, "reportedAt": null }
/// </code>
/// <c>reportedAt</c> is served as both <c>timestamp</c> and <c>chargingRemainingTimeLastUpdateDateTime</c>;
/// null = stamped with the time of the next battery read (and saved), so the report time stays put.
/// Set it back to null to report a new remaining time.
/// A <c>failNext</c> entry is popped by the next request to its service that passes the contract
/// checks, which answers with the entry's fixture body and status instead:
/// <code>
/// { "service": "kamereon", "status": 401, "fixture": "upstream/kamereon/unauthorized.json" }
/// { "service": "gigya", "status": 200, "fixture": "upstream/gigya/get-jwt.403005.json" }
/// </code>
/// <c>service</c> is <c>"gigya"</c> (the JWT fetch) or <c>"kamereon"</c> (everything else);
/// <c>fixture</c> is a path relative to tests/fixtures. <c>status</c> is required for upstream
/// fixtures, which record none, and may only repeat a car capture's own.
/// <para>
/// An unreadable or invalid file (bad JSON, unknown knob, bad value) answers every request with 400
/// and the reason, so a typo never silently runs a different scenario.
/// </para>
/// </summary>
public sealed record CarState
{
    public string Hvac { get; init; } = "off";

    public PendingChange? Pending { get; init; }

    /// <summary>
    /// When a command last took effect. The car reports a change with a newer <c>lastUpdateTime</c>,
    /// and the frontend confirms a command by it, so the captures' fixed timestamps alone (off's is
    /// older than on's) would never confirm a stop.
    /// </summary>
    public DateTimeOffset? HvacChangedAt { get; init; }

    public SimulatedLevels? Levels { get; init; }

    /// <summary>Separate from <see cref="Pending"/>: new levels and an HVAC change don't replace each other.</summary>
    public PendingLevels? PendingLevels { get; init; }

    public int ConfirmAfterSeconds { get; init; } = 15;

    public bool ConfirmCommands { get; init; } = true;

    public int LatencyMs { get; init; } = 500;

    public int JwtLifetimeSeconds { get; init; } = 900;

    public SimulatedCharge? Charge { get; init; }

    public IReadOnlyList<SimulatedFailure> FailNext { get; init; } = [];

    public string? Validate(FixtureStore fixtures)
    {
        if (!IsHvacValue(Hvac))
        {
            return $"\"hvac\" must be \"on\" or \"off\", not \"{Hvac}\".";
        }

        if (Pending is not null && !IsHvacValue(Pending.Hvac))
        {
            return "\"pending.hvac\" must be \"on\" or \"off\".";
        }

        if (ConfirmAfterSeconds < 0)
        {
            return "\"confirmAfterSeconds\" must not be negative.";
        }

        if (LatencyMs < 0)
        {
            return "\"latencyMs\" must not be negative.";
        }

        if (JwtLifetimeSeconds < 1)
        {
            // A JWT whose exp isn't after its iat breaks the Gigya contract.
            return "\"jwtLifetimeSeconds\" must be at least 1.";
        }

        foreach (var failure in FailNext)
        {
            if (failure.Service is not (SimulatedFailure.Gigya or SimulatedFailure.Kamereon))
            {
                return $"a \"failNext\" service must be \"{SimulatedFailure.Gigya}\" or \"{SimulatedFailure.Kamereon}\", not \"{failure.Service}\".";
            }

            if (failure.Status is < 100 or > 599)
            {
                return $"a \"failNext\" status must be an HTTP status (100–599), not {failure.Status}.";
            }

            if (!fixtures.TryGetResponse(failure.Fixture, failure.Status, out _, out var problem))
            {
                return $"a \"failNext\" {problem}";
            }
        }

        return null;
    }

    private static bool IsHvacValue(string value) => value is "on" or "off";
}

public sealed record SimulatedCharge(
    double PlugStatus,
    double ChargingStatus,
    double? ChargingRemainingTime,
    DateTimeOffset? ReportedAt = null
);

public sealed record PendingChange(string Hvac, DateTimeOffset At);

public sealed record SimulatedLevels(int SocMin, int SocTarget, DateTimeOffset ChangedAt);

public sealed record PendingLevels(int SocMin, int SocTarget, DateTimeOffset At);

public sealed record SimulatedFailure(string Service, string Fixture, int? Status = null)
{
    public const string Gigya = "gigya";
    public const string Kamereon = "kamereon";
}
