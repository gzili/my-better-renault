using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MyBetterRenault.Api.Tests;

/// <summary>
/// Test host. Uses the "Testing" environment (no Development or local settings files) and always
/// overrides Renault:CliPath so no test can reach the real CLI.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string FakeCliPath = "fake-renault-cli-not-used";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Renault:CliPath", FakeCliPath);
    }
}
