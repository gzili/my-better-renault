using Microsoft.AspNetCore.Http.HttpResults;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Features.Hvac;

internal static class HvacEndpoints
{
    public static IEndpointRouteBuilder MapHvacEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var hvac = endpoints.MapGroup("/api/hvac").WithTags("Hvac");

        hvac.MapGet("/status", GetStatusAsync)
            .WithName("GetHvacStatus")
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout);

        return endpoints;
    }

    // The request's abort token: a status query is pointless once the client has gone, so the CLI
    // process is killed (commands must not do this; see AGENTS.md "Cancellation").
    private static async Task<Ok<HvacStatusResponse>> GetStatusAsync(
        IRenaultClient renault, CancellationToken cancellationToken) =>
        TypedResults.Ok(HvacStatusMapping.ToResponse(await renault.GetHvacStatusAsync(cancellationToken)));
}
