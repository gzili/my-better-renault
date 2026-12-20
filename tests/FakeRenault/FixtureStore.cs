using System.Text.Json;

namespace FakeRenault;

/// <summary>
/// Serves tests/fixtures as HTTP responses: the body verbatim and the status from its meta. Upstream
/// fixtures record no status, so whoever serves one states it; a car capture's status was observed
/// and can't be served as another.
/// </summary>
public sealed class FixtureStore(string root)
{
    private const string MetaSuffix = ".meta.json";

    private readonly string _root = Path.GetFullPath(root);

    public FixtureResponse Response(string name, int? status = null) =>
        TryGetResponse(name, status, out var response, out var problem)
            ? response
            : throw new InvalidOperationException($"FakeRenault: {problem}");

    /// <param name="name">Path relative to tests/fixtures, e.g. <c>upstream/kamereon/unauthorized.json</c>.</param>
    public bool TryGetResponse(string name, int? status, out FixtureResponse response, out string problem)
    {
        response = new FixtureResponse(0, "");
        problem = "";
        var path = Path.GetFullPath(Path.Combine(_root, name));
        if (
            Path.IsPathRooted(name)
            || !path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || !name.EndsWith(".json", StringComparison.Ordinal)
            || name.EndsWith(MetaSuffix, StringComparison.Ordinal)
        )
        {
            problem =
                $"fixture \"{name}\" must be a body's path relative to tests/fixtures, such as \"upstream/kamereon/unauthorized.json\".";
            return false;
        }

        var metaPath = Path.ChangeExtension(path, null) + MetaSuffix;
        if (!File.Exists(path) || !File.Exists(metaPath))
        {
            problem = $"fixture \"{name}\" (with its meta) does not exist in tests/fixtures.";
            return false;
        }

        using var meta = JsonDocument.Parse(File.ReadAllText(metaPath));
        var recorded = meta.RootElement.GetProperty("status");
        if (recorded.ValueKind == JsonValueKind.Null)
        {
            if (status is null)
            {
                problem = $"fixture \"{name}\" records no HTTP status (upstream); state the status to serve it with.";
                return false;
            }
        }
        else if (status is { } chosen && chosen != recorded.GetInt32())
        {
            problem =
                $"fixture \"{name}\" was captured with status {recorded.GetInt32()}; it can't be served as {chosen}.";
            return false;
        }

        response = new FixtureResponse(status ?? recorded.GetInt32(), File.ReadAllText(path));
        return true;
    }
}

public sealed record FixtureResponse(int Status, string Body);
