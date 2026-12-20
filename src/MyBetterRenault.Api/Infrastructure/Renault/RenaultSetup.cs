using Microsoft.Extensions.Options;

namespace MyBetterRenault.Api.Infrastructure.Renault;

internal static class RenaultSetup
{
    /// <summary>The native Renault client and what it needs (ADR 0009).</summary>
    public static IServiceCollection AddRenaultClient(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(RenaultLimits.Default);
        services.AddSingleton(provider => new CredentialFile(
            Path.GetFullPath(
                Path.Combine(
                    provider.GetRequiredService<IHostEnvironment>().ContentRootPath,
                    provider.GetRequiredService<IOptions<RenaultOptions>>().Value.CredentialFile
                )
            )
        ));
        services.AddSingleton<IGigyaJwtSource, GigyaJwtProvider>();
        services.AddSingleton<IRenaultClient, HttpRenaultClient>();

        // No request loggers: Renault URLs hold the account ID and VIN, headers the API key and JWT.
        // No HttpClient timeout: RenaultLimits.OperationTimeout is the only one.
        services
            .AddHttpClient(GigyaJwtProvider.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers();
        services
            .AddHttpClient(HttpRenaultClient.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers();
        return services;
    }
}
