using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests;

/// <summary>
/// Test host: the real app in the "Testing" environment (no Development or local settings files),
/// talking to the simulated Renault (<see cref="Renault"/>, hosted in-process) through both of its
/// HTTP clients, with the simulator's fake credential file. No request can leave the process.
/// Logs are captured by FakeLogger (<see cref="Logs"/>).
/// </summary>
/// <remarks>
/// One per test: each gets its own simulator state file and JWT cache. The simulator starts with
/// <c>latencyMs: 0</c>; <see cref="WriteRenaultState"/> replaces the whole state.
/// </remarks>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly ObservingHandler _gigya;
    private readonly ObservingHandler _kamereon;

    public ApiFactory()
    {
        // Starting the simulator deletes its state file, so it starts before the state is written.
        _gigya = new ObservingHandler(Renault.Server.CreateHandler());
        _kamereon = new ObservingHandler(Renault.Server.CreateHandler());
        WriteRenaultState("""{ "latencyMs": 0 }""");
    }

    public FakeRenaultFactory Renault { get; } = new();

    /// <summary>The simulator's committed fake credential file, which the app is pointed at.</summary>
    public string CredentialFile
    {
        get
        {
            var contentRoot = Renault.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
            var configured = Renault.Services.GetRequiredService<IConfiguration>()["FakeRenault:CredentialFile"]!;
            return Path.GetFullPath(Path.Combine(contentRoot, configured));
        }
    }

    internal IReadOnlyList<ObservedRequest> GigyaRequests => _gigya.Requests;

    internal IReadOnlyList<ObservedRequest> KamereonRequests => _kamereon.Requests;

    public FakeLogCollector Logs => Services.GetFakeLogCollector();

    public void WriteRenaultState(string json) => Renault.WriteState(json);

    /// <summary>The same app with <paramref name="client"/> in place of the native client.</summary>
    internal WebApplicationFactory<Program> WithRenaultClient(IRenaultClient client) =>
        WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IRenaultClient>();
                services.AddSingleton(client);
            })
        );

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Renault.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Renault:CredentialFile", CredentialFile);
        builder.ConfigureTestServices(services =>
        {
            // One handler per client for the factory's lifetime: a rotated handler would be disposed,
            // and the simulator's handler with it.
            services
                .AddHttpClient(GigyaJwtProvider.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => _gigya)
                .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
            services
                .AddHttpClient(HttpRenaultClient.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => _kamereon)
                .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
            services.AddFakeLogging();
        });
    }
}
