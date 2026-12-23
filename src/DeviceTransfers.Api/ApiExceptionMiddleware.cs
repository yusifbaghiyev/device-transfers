using DeviceTransfers.Application;
using DeviceTransfers.Domain;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace DeviceTransfers.Api;

/// <summary>Turns exceptions into JSON errors. The message of an unexpected one is never sent out.</summary>
public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var (status, body) = Map(ex);
            if (status >= 500)
            {
                logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            }

            context.Response.Clear();
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(body);
        }
    }

    private static (int Status, object Body) Map(Exception exception) => exception switch
    {
        ValidationException validation => (StatusCodes.Status400BadRequest, new
        {
            error = "Validation Error",
            validationErrors = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())
        }),
        RouteException => (StatusCodes.Status400BadRequest, new { error = exception.Message }),
        NotFoundException => (StatusCodes.Status404NotFound, new { error = exception.Message }),
        ConflictException => (StatusCodes.Status409Conflict, new { error = exception.Message }),

        // Somebody else changed or completed the transfer between this request's read and its save
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict,
            new { error = "The record has been changed by another user. Please reload and try again." }),
        _ => (StatusCodes.Status500InternalServerError, new { error = "An error occurred while processing your request" })
    };
}
