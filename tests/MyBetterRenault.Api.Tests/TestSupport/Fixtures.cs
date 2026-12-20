using System.Text.Json;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Reads fixtures from tests/fixtures (copied next to the test assembly). Names are paths relative
/// to that folder, e.g. <c>kamereon/hvac-status.on.json</c>.
/// </summary>
internal static class Fixtures
{
    public static string Read(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", name);
        return File.Exists(path)
            ? File.ReadAllText(path)
            : throw new FileNotFoundException($"Fixture '{name}' not found in tests/fixtures.", path);
    }

    /// <summary>
    /// The fixture as an HTTP response: its body and the status from its meta. Upstream fixtures
    /// record no status, so the caller must choose one; a car capture's status was observed and
    /// can't be overridden with a different one.
    /// </summary>
    public static FixtureResponse Response(string name, int? status = null)
    {
        var body = Read(name);
        using var meta = JsonDocument.Parse(Read(FixtureMetaRules.MetaNameFor(name)));
        var recorded = meta.RootElement.GetProperty("status");

        if (recorded.ValueKind == JsonValueKind.Null)
        {
            return status is { } chosen
                ? new FixtureResponse(chosen, body)
                : throw new InvalidOperationException(
                    $"Fixture '{name}' records no HTTP status (upstream). Pass the status to serve it with."
                );
        }

        var observed = recorded.GetInt32();
        return status is null || status == observed
            ? new FixtureResponse(observed, body)
            : throw new InvalidOperationException(
                $"Fixture '{name}' was captured with status {observed}; it can't be served as {status}."
            );
    }
}

internal sealed record FixtureResponse(int Status, string Body);
