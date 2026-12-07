using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests;

public sealed class HostingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/api/hvac/status.json")]
    public async Task Unknown_api_route_returns_not_found_problem_details(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("not_found", problem.GetProperty("code").GetString());
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/some/client/route")]
    public async Task Non_api_route_serves_the_spa_index(string path)
    {
        var webRoot = Directory.CreateTempSubdirectory("spa-webroot-").FullName;
        File.WriteAllText(Path.Combine(webRoot, "index.html"), "<!doctype html><title>spa</title>");
        try
        {
            using var spaFactory = factory.WithWebHostBuilder(builder => builder.UseWebRoot(webRoot));
            using var client = spaFactory.CreateClient();

            using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("<title>spa</title>", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    [Fact]
    public void Test_host_overrides_cli_path()
    {
        var options = factory.Services.GetRequiredService<IOptions<RenaultOptions>>();

        Assert.Equal(ApiFactory.FakeCliPath, options.Value.CliPath);
    }

    [Fact]
    public void Startup_fails_without_cli_path()
    {
        using var factoryWithoutCliPath = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Testing"));

        var exception = Assert.Throws<OptionsValidationException>(() => factoryWithoutCliPath.CreateClient());
        Assert.Contains("CliPath", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Development_startup_resets_the_fake_car_and_hands_its_state_file_to_the_cli()
    {
        var directory = Directory.CreateTempSubdirectory("fake-car-reset-").FullName;
        var stateFile = Path.Combine(directory, "state.json");
        File.WriteAllText(stateFile, """{ "hvac": "on" }""");
        try
        {
            using var developmentFactory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder => builder
                    .UseEnvironment("Development")
                    .UseSetting("Renault:CliPath", ApiFactory.FakeCliPath)
                    .UseSetting("FakeCar:StateFile", stateFile));

            using var client = developmentFactory.CreateClient();

            Assert.False(File.Exists(stateFile), "The fake car's state survived startup.");
            Assert.Equal(stateFile, Environment.GetEnvironmentVariable(FakeCli.StateFileVariable));
        }
        finally
        {
            Environment.SetEnvironmentVariable(FakeCli.StateFileVariable, null);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Development_startup_works_before_the_fake_car_has_a_state_directory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fake-car-missing-{Guid.NewGuid():N}");
        var stateFile = Path.Combine(directory, "state.json");
        try
        {
            using var developmentFactory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder => builder
                    .UseEnvironment("Development")
                    .UseSetting("Renault:CliPath", ApiFactory.FakeCliPath)
                    .UseSetting("FakeCar:StateFile", stateFile));

            using var client = developmentFactory.CreateClient();

            Assert.Equal(stateFile, Environment.GetEnvironmentVariable(FakeCli.StateFileVariable));
        }
        finally
        {
            Environment.SetEnvironmentVariable(FakeCli.StateFileVariable, null);
        }
    }

    [Fact]
    public void Outside_development_the_fake_car_state_is_left_alone()
    {
        var directory = Directory.CreateTempSubdirectory("fake-car-reset-").FullName;
        var stateFile = Path.Combine(directory, "state.json");
        File.WriteAllText(stateFile, """{ "hvac": "on" }""");
        try
        {
            using var testingFactory = factory.WithWebHostBuilder(builder => builder
                .UseSetting("FakeCar:StateFile", stateFile));

            using var client = testingFactory.CreateClient();

            Assert.True(File.Exists(stateFile));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
