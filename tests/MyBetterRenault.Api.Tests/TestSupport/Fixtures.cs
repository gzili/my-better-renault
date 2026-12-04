namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>Reads files from tests/fixtures (copied next to the test assembly).</summary>
internal static class Fixtures
{
    public static string Read(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", name);
        return File.Exists(path)
            ? File.ReadAllText(path)
            : throw new FileNotFoundException($"Fixture '{name}' not found in tests/fixtures.", path);
    }
}
