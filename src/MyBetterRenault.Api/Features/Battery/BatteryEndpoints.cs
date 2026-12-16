using Microsoft.AspNetCore.Http.HttpResults;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Features.Battery;

internal static class BatteryEndpoints
{
    public static IEndpointRouteBuilder MapBatteryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var battery = endpoints.MapGroup("/api/battery").WithTags("Battery");

        battery.MapGet("/status", GetStatusAsync)
            .WithName("GetBatteryStatus")
            .ProducesRenaultProblems();

        return endpoints;
    }

    // The request's abort token, like the HVAC status query: see AGENTS.md "Cancellation".
    private static async Task<Ok<BatteryStatusResponse>> GetStatusAsync(
        IRenaultClient renault, ILoggerFactory loggers, CancellationToken cancellationToken) =>
        TypedResults.Ok(BatteryStatusMapping.ToResponse(
            await renault.GetBatteryStatusAsync(cancellationToken),
            loggers.CreateLogger(typeof(BatteryStatusMapping).FullName!)));
}
