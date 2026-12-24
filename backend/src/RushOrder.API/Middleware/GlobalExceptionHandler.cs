using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using RushOrder.Application.Common.Exceptions;
using Serilog;

namespace RushOrder.API.Middleware;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IDiagnosticContext diagnostics) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.TraceIdentifier;

        httpContext.Response.Headers["X-Correlation-ID"] = correlationId;

        var (title, status) = exception switch
        {
            ValidationException         => ("Validation failed", StatusCodes.Status400BadRequest),
            BusinessRuleException       => ("Business rule violation", StatusCodes.Status422UnprocessableEntity),
            NotFoundException           => ("Resource not found", StatusCodes.Status404NotFound),
            ForbiddenAccessException    => ("Forbidden", StatusCodes.Status403Forbidden),
            ArgumentException           => ("Bad request", StatusCodes.Status400BadRequest),
            KeyNotFoundException        => ("Resource not found", StatusCodes.Status404NotFound),
            UnauthorizedAccessException => ("Unauthorized", StatusCodes.Status401Unauthorized),
            _                           => ("An unexpected error occurred", StatusCodes.Status500InternalServerError)
        };

        // A refused request is the caller's mistake, not ours: one line is enough to trace it,
        // and a stack trace per bad token or invalid form would bury the real errors. A 403 gets
        // that line from the request log, which knows the tenant and the user; the reason goes with it.
        if (status == StatusCodes.Status403Forbidden)
            diagnostics.Set("Reason", exception.Message);
        else if (status < StatusCodes.Status500InternalServerError)
            logger.LogWarning(
                "Request refused with {Status}: {ExceptionType}: {Message} CorrelationId={CorrelationId} Path={Path}",
                status, exception.GetType().Name, exception.Message, correlationId, httpContext.Request.Path);
        else
            logger.LogError(exception,
                "Unhandled exception. CorrelationId={CorrelationId} Path={Path}",
                correlationId, httpContext.Request.Path);

        httpContext.Response.StatusCode = status;

        var problem = new ProblemDetails
        {
            Title    = title,
            Status   = status,
            Detail   = exception.Message,
            Instance = httpContext.Request.Path,
            Extensions = { ["correlationId"] = correlationId }
        };
        if (exception is BusinessRuleException { Code: { } code })
            problem.Extensions["code"] = code;

        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);

        return true;
    }
}
