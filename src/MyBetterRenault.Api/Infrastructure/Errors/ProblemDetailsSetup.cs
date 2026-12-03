namespace MyBetterRenault.Api.Infrastructure.Errors;

internal static class ProblemDetailsSetup
{
    public const string CodeExtension = "code";

    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context =>
            {
                var extensions = context.ProblemDetails.Extensions;
                if (extensions.ContainsKey(CodeExtension))
                {
                    return;
                }

                // Unhandled exceptions: generic message, no details leaked.
                if (context.ProblemDetails.Status == StatusCodes.Status500InternalServerError)
                {
                    context.ProblemDetails.Detail = null;
                    extensions[CodeExtension] = ApiErrorCodes.Internal;
                }
            });

    /// <summary>
    /// Unknown <c>/api</c> routes get a <c>not_found</c> ProblemDetails instead of the SPA's index.html.
    /// </summary>
    public static IEndpointConventionBuilder MapApiNotFoundFallback(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapFallback("/api/{**path}", () => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                extensions: new Dictionary<string, object?> { [CodeExtension] = ApiErrorCodes.NotFound }))
            .ExcludeFromDescription();
}
