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
            .ProducesRenaultProblems();

        hvac.MapPost("/start", StartAsync)
            .WithName("StartHvac")
            .ProducesValidationProblem()
            .ProducesRenaultProblems();

        hvac.MapPost("/stop", StopAsync)
            .WithName("StopHvac")
            .ProducesRenaultProblems();

        return endpoints;
    }

    private static RouteHandlerBuilder ProducesRenaultProblems(this RouteHandlerBuilder builder) =>
        builder
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout);

    // The request's abort token: a status query is pointless once the client has gone, so the CLI
    // process is killed (commands must not do this; see AGENTS.md "Cancellation").
    private static async Task<Ok<HvacStatusResponse>> GetStatusAsync(
        IRenaultClient renault, CancellationToken cancellationToken) =>
        TypedResults.Ok(HvacStatusMapping.ToResponse(await renault.GetHvacStatusAsync(cancellationToken)));

    private static async Task<Accepted> StartAsync(StartHvacRequest request, IRenaultClient renault)
    {
        await renault.StartHvacAsync(request.Temperature);
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Accepted> StopAsync(IRenaultClient renault)
    {
        await renault.StopHvacAsync();
        return TypedResults.Accepted((string?)null);
    }
}
