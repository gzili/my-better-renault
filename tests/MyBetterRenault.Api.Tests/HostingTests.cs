using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MyBetterRenault.Api.Infrastructure.Renault;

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
}
