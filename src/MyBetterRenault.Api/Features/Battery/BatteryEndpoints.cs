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

        battery.MapGet("/levels", GetLevelsAsync)
            .WithName("GetBatteryLevels")
            .ProducesRenaultProblems();

        battery.MapPut("/levels", SetLevelsAsync)
            .WithName("SetBatteryLevels")
            .ProducesValidationProblem()
            .ProducesRenaultProblems();

        return endpoints;
    }

    // The request's abort token, like the HVAC status query: see AGENTS.md "Cancellation".
    private static async Task<Ok<BatteryStatusResponse>> GetStatusAsync(
        IRenaultClient renault, ILoggerFactory loggers, CancellationToken cancellationToken) =>
        TypedResults.Ok(BatteryStatusMapping.ToResponse(
            await renault.GetBatteryStatusAsync(cancellationToken),
            loggers.CreateLogger(typeof(BatteryStatusMapping).FullName!)));

    private static async Task<Ok<BatteryLevelsResponse>> GetLevelsAsync(
        IRenaultClient renault, CancellationToken cancellationToken) =>
        TypedResults.Ok(BatteryLevelsMapping.ToResponse(await renault.GetBatteryLevelsAsync(cancellationToken)));

    private static async Task<Accepted> SetLevelsAsync(SetBatteryLevelsRequest request, IRenaultClient renault)
    {
        await renault.SetBatteryLevelsAsync(request.ReserveLevel, request.ChargeLimit);
        return TypedResults.Accepted((string?)null);
    }
}
