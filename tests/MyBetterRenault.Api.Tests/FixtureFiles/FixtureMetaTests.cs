using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.FixtureFiles;

public sealed class FixtureMetaTests : IDisposable
{
    private const string CarMeta =
        """{ "source": "car", "status": 200, "capturedAt": "2026-12-01", "capturedWith": "renault-api CLI 0.6.3" }""";

    private const string UpstreamMeta = """
        {
          "source": "upstream",
          "status": null,
          "upstream": {
            "version": "0.6.3",
            "path": "tests/fixtures/x.json"
          }
        }
        """;

    private readonly string _root = Directory.CreateTempSubdirectory("fixtures-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Every_fixture_in_the_repository_has_a_valid_meta()
    {
        // The source tree, not the build output: the output keeps copies of deleted fixtures.
        var problems = FixtureMetaRules.Check(SourceFixturesFolder());

        Assert.True(problems.Count == 0, "Fixture meta problems:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void Valid_car_and_upstream_fixtures_pass()
    {
        Write("kamereon/hvac-status.on.json", "{}");
        Write("kamereon/hvac-status.on.meta.json", CarMeta);
        Write("upstream/gigya/get-jwt.403005.json", "{}");
        Write("upstream/gigya/get-jwt.403005.meta.json", UpstreamMeta);
        Write("README.md", "# Fixtures");

        Assert.Empty(FixtureMetaRules.Check(_root));
    }

    [Fact]
    public void Body_without_meta_is_reported()
    {
        Write("kamereon/hvac-status.on.json", "{}");

        var problem = Assert.Single(FixtureMetaRules.Check(_root));
        Assert.Contains("missing kamereon/hvac-status.on.meta.json", problem);
    }

    [Fact]
    public void Meta_without_body_is_reported()
    {
        Write("kamereon/hvac-status.on.meta.json", CarMeta);

        Assert.Contains("no fixture body", Assert.Single(FixtureMetaRules.Check(_root)));
    }

    [Theory]
    [InlineData("""{ "status": 200, "capturedAt": "2026-12-01", "capturedWith": "x" }""", "\"source\" must be")]
    [InlineData("""{ "source": "made-up", "status": 200 }""", "\"source\" must be")]
    [InlineData("""{ "source": "car", "capturedAt": "2026-12-01", "capturedWith": "x" }""", "\"status\" must be")]
    [InlineData(
        """{ "source": "car", "status": null, "capturedAt": "2026-12-01", "capturedWith": "x" }""",
        "\"status\" must be"
    )]
    [InlineData("""{ "source": "car", "status": 200, "capturedWith": "x" }""", "\"capturedAt\" must be")]
    [InlineData(
        """{ "source": "car", "status": 200, "capturedAt": "1 Dec", "capturedWith": "x" }""",
        "\"capturedAt\" must be"
    )]
    [InlineData("""{ "source": "car", "status": 200, "capturedAt": "2026-12-01" }""", "\"capturedWith\" must")]
    [InlineData(
        """{ "source": "car", "status": 200, "capturedAt": "2026-12-01", "capturedWith": "x", "exitCode": 0 }""",
        "unknown key \"exitCode\""
    )]
    [InlineData("""not json""", "not valid JSON")]
    [InlineData("""[]""", "must be a JSON object")]
    public void Invalid_car_meta_is_reported(string meta, string expected) =>
        Assert.Contains(expected, Assert.Single(FixtureMetaRules.CheckMeta("kamereon/hvac-status.on.json", meta)));

    [Theory]
    [InlineData(
        """{ "source": "upstream", "upstream": { "version": "0.6.3", "path": "p" } }""",
        "\"status\" must be present"
    )]
    [InlineData(
        """{ "source": "upstream", "status": "403", "upstream": { "version": "0.6.3", "path": "p" } }""",
        "\"status\" must be present"
    )]
    [InlineData("""{ "source": "upstream", "status": null }""", "\"upstream\" must hold")]
    [InlineData("""{ "source": "upstream", "status": null, "upstream": { "path": "p" } }""", "\"upstream\" must hold")]
    [InlineData(
        """{ "source": "upstream", "status": null, "upstream": { "version": "0.6.3" } }""",
        "\"upstream\" must hold"
    )]
    public void Invalid_upstream_meta_is_reported(string meta, string expected) =>
        Assert.Contains(
            expected,
            Assert.Single(FixtureMetaRules.CheckMeta("upstream/kamereon/unauthorized.json", meta))
        );

    [Fact]
    public void Upstream_meta_with_a_recorded_status_is_valid() =>
        Assert.Empty(
            FixtureMetaRules.CheckMeta(
                "upstream/kamereon/unauthorized.json",
                """{ "source": "upstream", "status": 401, "upstream": { "version": "0.6.3", "path": "p" } }"""
            )
        );

    [Fact]
    public void Upstream_fixture_outside_the_upstream_folder_is_reported() =>
        Assert.Contains(
            "live only under upstream/",
            Assert.Single(FixtureMetaRules.CheckMeta("kamereon/unauthorized.json", UpstreamMeta))
        );

    [Fact]
    public void Car_fixture_inside_the_upstream_folder_is_reported() =>
        Assert.Contains(
            "can't live under upstream/",
            Assert.Single(FixtureMetaRules.CheckMeta("upstream/kamereon/hvac-status.on.json", CarMeta))
        );

    [Fact]
    public void Response_serves_a_car_capture_with_its_recorded_status()
    {
        var response = Fixtures.Response("kamereon/hvac-status.on.json");

        Assert.Equal(200, response.Status);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.on.json"), response.Body);
    }

    [Fact]
    public void Response_accepts_a_car_capture_status_that_matches() =>
        Assert.Equal(200, Fixtures.Response("kamereon/hvac-status.on.json", 200).Status);

    [Fact]
    public void Response_refuses_to_override_a_car_capture_status() =>
        Assert.Throws<InvalidOperationException>(() => Fixtures.Response("kamereon/hvac-status.on.json", 500));

    [Fact]
    public void Response_serves_an_upstream_fixture_with_the_chosen_status()
    {
        var response = Fixtures.Response("upstream/kamereon/unauthorized.json", 401);

        Assert.Equal(401, response.Status);
        Assert.Contains("err.func.wired.unauthorized", response.Body);
    }

    [Fact]
    public void Response_requires_a_status_for_an_upstream_fixture()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Fixtures.Response("upstream/kamereon/unauthorized.json")
        );

        Assert.Contains("Pass the status", exception.Message);
    }

    private void Write(string name, string content)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static string SourceFixturesFolder()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            var candidate = Path.Combine(directory.FullName, "tests", "fixtures");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("tests/fixtures not found above the test assembly.");
    }
}
