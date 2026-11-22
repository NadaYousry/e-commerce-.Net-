using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Services;

/// <summary>A requested record doesn't exist (or isn't visible to the caller). Returned as 404.</summary>
public sealed class NotFoundException(string message) : Exception(message);

/// <summary>The request is valid but breaks a business rule (out of stock, already paid...). Returned as 409.</summary>
public sealed class BusinessRuleException(string message) : Exception(message);

/// <summary>The caller is known but not allowed to do this (e.g. a deactivated account signing in). Returned as 403.</summary>
public sealed class ForbiddenException(string message) : Exception(message);

/// <summary>The request claims to be signed in, but its token is missing, expired or revoked. Returned as 401.</summary>
public sealed class UnauthenticatedException(string message) : Exception(message);

/// <summary>
/// Turns the exceptions above (and RequestValidationException) into ProblemDetails responses,
/// so services can simply throw and controllers don't need try/catch blocks.
/// Any other exception is left to the default handler, which returns a generic 500 without leaking details.
/// </summary>
public sealed class ApiExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            RequestValidationException validation => new ValidationProblemDetails(validation.Errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
            },
            NotFoundException notFound => new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = notFound.Message },
            BusinessRuleException rule => new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = rule.Message },
            ForbiddenException forbidden => new ProblemDetails { Status = StatusCodes.Status403Forbidden, Title = forbidden.Message },
            UnauthenticatedException unauthenticated => new ProblemDetails { Status = StatusCodes.Status401Unauthorized, Title = unauthenticated.Message },
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
