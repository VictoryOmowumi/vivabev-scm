using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VivaBev.SharedKernel.Domain;
using VivaBev.SharedKernel.Errors;

namespace VivaBev.Api.Host;

internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            DomainException => (StatusCodes.Status400BadRequest, "Business rule violated"),
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            ForbiddenException => (StatusCodes.Status403Forbidden, "Not allowed"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Changed by someone else; reload and try again"),
            ConflictException => (StatusCodes.Status409Conflict, "Busy; try again"),
            _ => (0, string.Empty)
        };

        if (status == 0)
            return false; // unknown error: let ASP.NET Core return a 500

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                // EF's own concurrency message is about rows and keys; say what happened instead
                Detail = exception is DbUpdateConcurrencyException
                    ? "Someone else changed this at the same moment. Reload the page and try again."
                    : exception.Message
            }
        });
    }
}