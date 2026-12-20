using System.Text.Json;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// The provenance rules every fixture's <c>.meta.json</c> must follow (ADR 0009, Fixtures).
/// Returns one message per problem, each saying how to fix it.
/// </summary>
internal static class FixtureMetaRules
{
    private const string MetaSuffix = ".meta.json";
    private const string UpstreamFolder = "upstream";
    private const string Help = "See tests/fixtures/README.md.";

    private static readonly HashSet<string> CarKeys = ["source", "status", "capturedAt", "capturedWith"];
    private static readonly HashSet<string> UpstreamKeys = ["source", "status", "upstream"];

    public static string MetaNameFor(string bodyName) => Path.ChangeExtension(bodyName, null) + MetaSuffix;

    /// <summary>Checks every fixture under <paramref name="root"/> (README files excepted).</summary>
    public static IReadOnlyList<string> Check(string root)
    {
        var problems = new List<string>();
        var files = Directory
            .EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(name => !Path.GetFileName(name).Equals("README.md", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
        var names = files.ToHashSet(StringComparer.Ordinal);

        foreach (var meta in files.Where(IsMeta))
        {
            if (!files.Any(body => !IsMeta(body) && MetaNameFor(body) == meta))
            {
                problems.Add($"{meta}: no fixture body next to it. Delete it or restore its body. {Help}");
            }
        }

        foreach (var body in files.Where(name => !IsMeta(name)))
        {
            var meta = MetaNameFor(body);
            if (!names.Contains(meta))
            {
                problems.Add($"{body}: missing {meta}. Every fixture needs one, stating where it came from. {Help}");
                continue;
            }

            problems.AddRange(CheckMeta(body, File.ReadAllText(Path.Combine(root, meta))));
        }

        return problems;
    }

    /// <summary>Checks one fixture's meta; <paramref name="body"/> is its path relative to tests/fixtures.</summary>
    public static IEnumerable<string> CheckMeta(string body, string metaJson)
    {
        var meta = MetaNameFor(body);
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(metaJson);
            root = document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            return [$"{meta}: not valid JSON ({exception.Message}). {Help}"];
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return [$"{meta}: must be a JSON object. {Help}"];
        }

        var underUpstream = body.StartsWith(UpstreamFolder + "/", StringComparison.Ordinal);
        var source =
            root.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;

        return source switch
        {
            "car" when underUpstream =>
            [
                $"{meta}: a capture from our car can't live under {UpstreamFolder}/. Move it to a folder named after its service (e.g. kamereon/). {Help}",
            ],
            "car" => CheckCar(meta, root),
            "upstream" when !underUpstream =>
            [
                $"{meta}: renault-api's fixtures live only under {UpstreamFolder}/<service>/, apart from our captures. Move it there. {Help}",
            ],
            "upstream" => CheckUpstream(meta, root),
            _ =>
            [
                $"{meta}: \"source\" must be \"car\" (our own sanitized capture) or \"upstream\" (renault-api's fixture). Never invent a fixture. {Help}",
            ],
        };
    }

    private static IEnumerable<string> CheckCar(string meta, JsonElement root)
    {
        foreach (var unknown in UnknownKeys(root, CarKeys))
        {
            yield return $"{meta}: unknown key \"{unknown}\". A car meta has exactly {string.Join(", ", CarKeys)}. {Help}";
        }

        if (!root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Number)
        {
            yield return $"{meta}: \"status\" must be the HTTP status the capture came with (a number). {Help}";
        }

        if (
            !root.TryGetProperty("capturedAt", out var at)
            || at.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(at.GetString(), "yyyy-MM-dd", out _)
        )
        {
            yield return $"{meta}: \"capturedAt\" must be the capture date as \"yyyy-MM-dd\". {Help}";
        }

        if (!IsNonEmptyString(root, "capturedWith"))
        {
            yield return $"{meta}: \"capturedWith\" must name the tool and version used for the capture. {Help}";
        }
    }

    private static IEnumerable<string> CheckUpstream(string meta, JsonElement root)
    {
        foreach (var unknown in UnknownKeys(root, UpstreamKeys))
        {
            yield return $"{meta}: unknown key \"{unknown}\". An upstream meta has exactly {string.Join(", ", UpstreamKeys)}. {Help}";
        }

        if (
            !root.TryGetProperty("status", out var status)
            || status.ValueKind is not (JsonValueKind.Null or JsonValueKind.Number)
        )
        {
            yield return $"{meta}: \"status\" must be present: null when renault-api's fixture records no HTTP status, else that status. {Help}";
        }

        if (
            !root.TryGetProperty("upstream", out var upstream)
            || upstream.ValueKind != JsonValueKind.Object
            || !IsNonEmptyString(upstream, "version")
            || !IsNonEmptyString(upstream, "path")
        )
        {
            yield return $"{meta}: \"upstream\" must hold the renault-api \"version\" and the fixture's \"path\" in that repository. {Help}";
        }
    }

    private static bool IsMeta(string name) => name.EndsWith(MetaSuffix, StringComparison.Ordinal);

    private static bool IsNonEmptyString(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(value.GetString());

    private static IEnumerable<string> UnknownKeys(JsonElement root, HashSet<string> allowed) =>
        root.EnumerateObject().Select(p => p.Name).Where(name => !allowed.Contains(name));
}
