namespace FakeRenault;

/// <summary>
/// The simulated Renault (ADR 0010): Gigya's JWT fetch and the Kamereon endpoints the app uses, on
/// one loopback port, behind a stateful car. Never talks to Renault.
/// </summary>
/// <remarks>
/// An explicit, namespaced class rather than top-level statements: tests host both this app and the
/// API with <c>WebApplicationFactory&lt;Program&gt;</c>, and two global <c>Program</c> types would clash.
/// </remarks>
public sealed partial class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Paths are resolved lazily: WebApplicationFactory's settings only reach the configuration
        // when the app is built.
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(services => FakeCredentials.Load(PathSetting(services, "CredentialFile")));
        builder.Services.AddSingleton(services => new FixtureStore(PathSetting(services, "FixturesDirectory")));
        builder.Services.AddSingleton(services => new CarStateFile(
            PathSetting(services, "StateFile"),
            services.GetRequiredService<FixtureStore>()
        ));
        builder.Services.AddSingleton<JwtIssuer>();
        builder.Services.AddSingleton<Simulator>();

        var app = builder.Build();

        // Fail at startup, not on the first request, when the credential file is broken.
        app.Services.GetRequiredService<FakeCredentials>();
        // Back to the defaults on every simulator start (and only then: the scenario survives API restarts).
        app.Services.GetRequiredService<CarStateFile>().Delete();

        app.Run(app.Services.GetRequiredService<Simulator>().HandleAsync);
        app.Run();
    }

    private static string PathSetting(IServiceProvider services, string name)
    {
        var key = $"FakeRenault:{name}";
        var value = services.GetRequiredService<IConfiguration>()[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"FakeRenault: the setting {key} is missing.");
        }

        var contentRoot = services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        return Path.GetFullPath(Path.Combine(contentRoot, value));
    }
}
