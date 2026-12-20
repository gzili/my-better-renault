using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests;

/// <remarks>A class fixture: these tests never reach the simulated Renault, so they can share one.</remarks>
public sealed class HostingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/api/hvac/status.json")]
    public async Task Unknown_api_route_returns_not_found_problem_details(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            new Uri(path, UriKind.Relative),
            TestContext.Current.CancellationToken
        );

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

            using var response = await client.GetAsync(
                new Uri(path, UriKind.Relative),
                TestContext.Current.CancellationToken
            );

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains(
                "<title>spa</title>",
                await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
                StringComparison.Ordinal
            );
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    [Fact]
    public void Test_host_uses_the_simulators_fake_credential_file()
    {
        var options = factory.Services.GetRequiredService<IOptions<RenaultOptions>>();

        Assert.Equal(factory.CredentialFile, options.Value.CredentialFile);
        Assert.EndsWith(
            Path.Combine("tests", "FakeRenault", "fake-credentials.json"),
            options.Value.CredentialFile,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Startup_fails_without_a_credential_file_setting()
    {
        using var factoryWithoutCredentialFile = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Testing")
        );

        var exception = Assert.Throws<OptionsValidationException>(() => factoryWithoutCredentialFile.CreateClient());
        Assert.Contains("CredentialFile", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Development_points_at_the_simulators_fake_credential_file()
    {
        using var developmentFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development")
        );

        var credentialFile = developmentFactory.Services.GetRequiredService<CredentialFile>();

        // Read through the same path resolution the app uses: relative to the content root.
        var credentials = credentialFile.Read();
        Assert.Equal("http://127.0.0.1:5090", credentials.KamereonRootUrl);
        Assert.Equal("http://127.0.0.1:5090", credentials.GigyaRootUrl);
    }
}
