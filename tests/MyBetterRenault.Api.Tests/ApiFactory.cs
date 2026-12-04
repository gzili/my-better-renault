using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests;

/// <summary>
/// Test host. Uses the "Testing" environment (no Development or local settings files) and always
/// overrides Renault:CliPath so no test can reach the real CLI. The process runner is replaced by
/// <see cref="Runner"/>, and logs are captured by FakeLogger (<see cref="Logs"/>).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string FakeCliPath = "fake-renault-cli-not-used";

    internal ScriptedCliRunner Runner { get; } = new();

    public FakeLogCollector Logs => Services.GetFakeLogCollector();

    /// <summary>Call at the start of every test that scripts the runner or reads logs.</summary>
    public void Reset()
    {
        Runner.Reset();
        Logs.Clear();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Renault:CliPath", FakeCliPath);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICliProcessRunner>();
            services.AddSingleton<ICliProcessRunner>(Runner);
            services.AddFakeLogging();
        });
    }
}
