using Microsoft.AspNetCore.Diagnostics;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Infrastructure.Errors;

/// <summary>
/// <see cref="RenaultException"/> → ProblemDetails with its <c>code</c>. Written through
/// <see cref="IProblemDetailsService"/> so <c>CustomizeProblemDetails</c> still runs. Never echoes
/// the exception message; the client has already logged the details.
/// </summary>
internal sealed class RenaultExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        if (exception is not RenaultException renaultException)
        {
            return false;
        }

        var (status, title) = ApiErrorCodes.Describe(renaultException.Code);
        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails =
                {
                    Status = status,
                    Title = title,
                    Extensions = { [ProblemDetailsSetup.CodeExtension] = renaultException.Code },
                },
            }
        );
    }
}
