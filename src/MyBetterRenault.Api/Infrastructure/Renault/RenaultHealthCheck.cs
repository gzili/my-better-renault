using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// <c>/health</c>: the credential file, a Gigya JWT (cached when possible) and the target. Never
/// calls Kamereon, so nothing reaches the car (ADR 0009, "Health endpoint"). Spec: HealthEndpointTests.
/// </summary>
/// <remarks>
/// The reason is a <see cref="RenaultException"/> message, which names keys, never values. The
/// framework logs each Degraded or Unhealthy run with it.
/// </remarks>
internal sealed class RenaultHealthCheck(CredentialFile credentialFile, IGigyaJwtSource jwtSource) : IHealthCheck
{
    public const string Name = "renault";

    // Unescaped quotes and apostrophes, so deploy.ps1's sed and a human read the reason as written.
    // Safe: always served as application/json, never embedded in HTML.
    private static readonly JsonSerializerOptions ResponseJsonOptions = new(JsonSerializerOptions.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        string? target = null;
        try
        {
            var credentials = credentialFile.Read();
            target = TargetOf(credentials.GigyaRootUrl, credentials.KamereonRootUrl);
            await jwtSource.GetAsync(cancellationToken);
            return HealthCheckResult.Healthy(data: Data(target, code: null));
        }
        catch (RenaultException ex)
        {
            // Only the login being refused is the app's problem; Gigya being down is Renault's.
            var status = ex.Code is ApiErrorCodes.RenaultNotConfigured or ApiErrorCodes.AuthRequired
                ? HealthStatus.Unhealthy
                : HealthStatus.Degraded;
            return new HealthCheckResult(status, ex.Message, data: Data(target, ex.Code));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new HealthCheckResult(
                HealthStatus.Unhealthy,
                "An unexpected error occurred; see the app's log.",
                ex,
                Data(target, ApiErrorCodes.Internal)
            );
        }
    }

    /// <summary><c>simulated</c> when both root URLs are loopback (the simulator, ADR 0010), else <c>real</c>.</summary>
    public static string TargetOf(string gigyaRootUrl, string kamereonRootUrl) =>
        new Uri(gigyaRootUrl).IsLoopback && new Uri(kamereonRootUrl).IsLoopback ? "simulated" : "real";

    /// <summary>
    /// <c>{ status, target, code, reason }</c>, deliberately outside <c>/api</c> and <c>openapi.json</c>:
    /// <c>deploy.ps1</c> and agents read it, the SPA doesn't.
    /// </summary>
    public static Task WriteResponseAsync(HttpContext context, HealthReport report)
    {
        var entry = report.Entries[Name];
        var details = (Details)entry.Data[Name];
        context.Response.ContentType = "application/json";
        return JsonSerializer.SerializeAsync(
            context.Response.Body,
            new HealthResponse(
                entry.Status.ToString(),
                details.Target,
                details.Code,
                entry.Status == HealthStatus.Healthy ? null : entry.Description
            ),
            ResponseJsonOptions,
            context.RequestAborted
        );
    }

    private static Dictionary<string, object> Data(string? target, string? code) =>
        new() { [Name] = new Details(target, code) };

    /// <summary>What the check hands the writer. The reason travels as the description, which the framework logs.</summary>
    private sealed record Details(string? Target, string? Code);

    private sealed record HealthResponse(string Status, string? Target, string? Code, string? Reason);
}

internal static class RenaultHealthCheckSetup
{
    public static IServiceCollection AddRenaultHealthCheck(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<RenaultHealthCheck>(RenaultHealthCheck.Name);
        return services;
    }

    public static void MapRenaultHealthCheck(this IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapHealthChecks(
                "/health",
                new HealthCheckOptions { ResponseWriter = RenaultHealthCheck.WriteResponseAsync }
            )
            .ExcludeFromDescription();
}
