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

                // Statuses without a case (405, 415) get no code on purpose: only a frontend bug causes
                // them, and development catches that.
                switch (context.ProblemDetails.Status)
                {
                    // Unhandled exceptions: generic message, no details leaked.
                    case StatusCodes.Status500InternalServerError:
                        context.ProblemDetails.Detail = null;
                        extensions[CodeExtension] = ApiErrorCodes.Internal;
                        break;

                    // Validation failures (AddValidation) and binding failures (bad JSON, wrong
                    // types, missing body) share one code.
                    case StatusCodes.Status400BadRequest:
                        extensions[CodeExtension] = ApiErrorCodes.Validation;
                        break;

                    // No such route (written by UseStatusCodePages).
                    case StatusCodes.Status404NotFound:
                        extensions[CodeExtension] = ApiErrorCodes.NotFound;
                        break;
                }
            }
        );

    /// <summary>
    /// Serves the SPA's index.html for client-side routes, but never under <c>/api</c>: unknown API
    /// routes fall through to a 404 that UseStatusCodePages turns into a <c>not_found</c> ProblemDetails.
    /// </summary>
    /// <remarks>
    /// Not an <c>/api/{**path}</c> fallback endpoint: that would also win whenever routing rejects
    /// a real endpoint (wrong content type → 415, wrong method → 405) and turn those into 404s.
    /// </remarks>
    public static void MapSpaFallback(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapFallbackToFile("{*path:nonfile:regex(^(?!api(/|$)))}", "index.html");
        // The regex constraint rejects an empty catch-all, so the root needs its own route.
        endpoints.MapFallbackToFile("/", "index.html");
    }
}
