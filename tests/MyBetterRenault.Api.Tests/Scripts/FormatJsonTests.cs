using System.Diagnostics;

namespace MyBetterRenault.Api.Tests.Scripts;

/// <summary>scripts/format-json.cs, which lays out the JSON in C# raw strings.</summary>
public sealed class FormatJsonTests : IDisposable
{
    private const string Long =
        "a value long enough to push every line that holds it over the limit of 120 characters, whatever is around it";

    private const string Half = "a value that takes up about half of a line but not more";

    private static readonly TimeSpan Guard = TimeSpan.FromMinutes(2);

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("format-json-tests-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Delete(recursive: true);

    // One run for all cases: each run of the script starts a process.
    [Fact]
    public async Task Json_goes_on_one_line_if_it_fits_there_or_on_the_next_and_is_fully_expanded_otherwise()
    {
        (string Name, string Input, string Expected)[] cases =
        [
            Unchanged("fits", """"Use("""{"a":1, "b":[1,2]}""");""""),
            Unchanged("too long but not JSON", $$""""Use("""{"a": oops, "b": "{{Long}}"}""");""""),
            Unchanged("too long but prose", $""""Use("""{Long} {Long}""");""""),
            Unchanged("too long but nothing to expand", $$""""Use("{{Long}}", """{}""");""""),
            Unchanged(
                "switched off",
                $$""""
                // json-format: off
                Use("""{"a":"{{Long}}"}""");
                """"
            ),
            (
                "multi-line but fits",
                """"
                Use("""
                    { "a": 1.0,
                      "b": [ { "c": "x, \u002B {y}" }, [], {} ] }
                    """, 2);
                """",
                """"
                Use("""{ "a": 1.0, "b": [{ "c": "x, \u002B {y}" }, [], {}] }""", 2);
                """"
            ),
            (
                "too long",
                $$""""
                    Use("""{"a":"{{Long}}","b":[1,{"c":[]}]}"""u8);
                """",
                $$""""
                    Use("""
                        {
                          "a": "{{Long}}",
                          "b": [
                            1,
                            {
                              "c": []
                            }
                          ]
                        }
                        """u8);
                """"
            ),
            (
                "too long on its own line",
                $$""""
                Use(
                    """{ "a": "{{Long}}" }""",
                    2);
                """",
                $$""""
                Use(
                    """
                    {
                      "a": "{{Long}}"
                    }
                    """,
                    2);
                """"
            ),
            (
                "only the longest of two is expanded if that is enough",
                $$""""Use("""{"a":1}""", """{"b":"{{Long}}"}""", """{"c":3}""");"""",
                $$""""
                Use("""{"a":1}""", """
                    {
                      "b": "{{Long}}"
                    }
                    """, """{"c":3}""");
                """"
            ),
            (
                "fits after a line break",
                $$""""
                    private const string Body = """{"a":"{{Half}}","b":"some more text, to be too long"}""";
                """",
                $$""""
                    private const string Body =
                        """{"a":"{{Half}}","b":"some more text, to be too long"}""";
                """"
            ),
            (
                "expanded but fits after a line break",
                $$""""
                Respond("some text to make it too long", """
                    {
                      "a": "{{Half}}",
                      "b": "some more text"
                    }
                    """, 2);
                """",
                $$""""
                Respond("some text to make it too long",
                    """{ "a": "{{Half}}", "b": "some more text" }""", 2);
                """"
            ),
            (
                "two that fit on a line each",
                $$""""Use("""{"a":"{{Half}}, longer"}""", """{"b":"{{Half}}"}""");"""",
                $$""""
                Use("""{"a":"{{Half}}, longer"}""",
                    """{"b":"{{Half}}"}""");
                """"
            ),
            (
                "one fits after a line break, the other nowhere",
                $$""""Use("""{"a":"{{Long}}"}""", """{"b":"{{Half}}"}""", "fits on its own line but not after that");"""",
                $$""""
                Use("""
                    {
                      "a": "{{Long}}"
                    }
                    """,
                    """{"b":"{{Half}}"}""", "fits on its own line but not after that");
                """"
            ),
            (
                "interpolations",
                $$$$""""Use($$"""{"a":"{{x}} {{{{Long}}}}","b":{{Get("y", 2)}},"c":{"d":{{z}} } }""");"""",
                $$$$""""
                Use($$"""
                    {
                      "a": "{{x}} {{{{Long}}}}",
                      "b": {{Get("y", 2)}},
                      "c": {
                        "d": {{z}}
                      }
                    }
                    """);
                """"
            ),
        ];
        foreach (var (name, input, _) in cases)
        {
            await File.WriteAllTextAsync(PathOf(name), input + "\n", Ct);
        }

        Assert.Equal(1, await RunAsync("--verify"));
        Assert.All(cases, test => Assert.Equal(test.Input + "\n", File.ReadAllText(PathOf(test.Name))));

        Assert.Equal(0, await RunAsync());
        Assert.All(cases, test => Assert.Equal(test.Expected + "\n", File.ReadAllText(PathOf(test.Name))));

        Assert.Equal(0, await RunAsync("--verify"));
    }

    private static (string Name, string Input, string Expected) Unchanged(string name, string code) =>
        (name, code, code);

    private string PathOf(string name) => Path.Combine(_directory.FullName, name + ".cs");

    private async Task<int> RunAsync(params string[] options)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = RepositoryRoot(),
            RedirectStandardOutput = true,
        };
        string[] arguments =
        [
            "run",
            "scripts/format-json.cs",
            "--",
            .. options,
            .. Directory.GetFiles(_directory.FullName),
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = await process.StandardOutput.ReadToEndAsync(Ct).WaitAsync(Guard, Ct);
        await process.WaitForExitAsync(Ct).WaitAsync(Guard, Ct);
        TestContext.Current.TestOutputHelper?.WriteLine(output);
        return process.ExitCode;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "MyBetterRenault.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("MyBetterRenault.slnx not found.");
        }

        return directory.FullName;
    }
}
