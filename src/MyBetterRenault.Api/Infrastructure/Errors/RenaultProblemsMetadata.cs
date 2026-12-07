namespace MyBetterRenault.Api.Infrastructure.Errors;

internal static class RenaultProblemsMetadata
{
    /// <summary>The ProblemDetails statuses any endpoint calling <c>IRenaultClient</c> can return.</summary>
    public static RouteHandlerBuilder ProducesRenaultProblems(this RouteHandlerBuilder builder) =>
        builder
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout);
}
