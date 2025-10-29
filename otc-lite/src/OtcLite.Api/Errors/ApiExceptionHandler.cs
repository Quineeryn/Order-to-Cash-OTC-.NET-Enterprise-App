using System.Net;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace OtcLite.Api.Errors;

public sealed class ApiExceptionHandler : IExceptionHandler
{
    private readonly ILogger<ApiExceptionHandler> _logger;

    public ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken _)
    {
        // default
        var status = StatusCodes.Status500InternalServerError;
        var title  = "An unexpected error occurred.";
        string? type = "about:blank";
        object? extensions = null;

        switch (exception)
        {
            // 422 — FluentValidation
            case ValidationException vex:
                status = StatusCodes.Status422UnprocessableEntity;
                title  = "Validation failed";
                type   = "https://httpstatuses.com/422";
                var errors = vex.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
                extensions = new Dictionary<string, object?> { ["errors"] = errors };
                break;

            // 404 — data tidak ada
            case KeyNotFoundException:
                status = StatusCodes.Status404NotFound;
                title  = "Resource not found";
                type   = "https://httpstatuses.com/404";
                break;

            // 409 — konflik versi (ETag/rowversion)
            case DbUpdateConcurrencyException:
                status = StatusCodes.Status409Conflict;
                title  = "Concurrency conflict";
                type   = "https://httpstatuses.com/409";
                break;

            // 400/409 — constraint DB (unique key, FK)
            case DbUpdateException dbex when dbex.InnerException is SqlException sql:
                if (sql.Number is 2627 or 2601) // unique violation
                {
                    status = StatusCodes.Status409Conflict;
                    title  = "Duplicate resource";
                    type   = "https://httpstatuses.com/409";
                }
                else
                {
                    status = StatusCodes.Status400BadRequest;
                    title  = "Database update failed";
                    type   = "https://httpstatuses.com/400";
                }
                break;

            // 400 — operasi tidak valid dari sisi domain
            case InvalidOperationException:
                status = StatusCodes.Status400BadRequest;
                title  = exception.Message; // contoh: "Customer code already exists."
                type   = "https://httpstatuses.com/400";
                break;

            // default: 500
            default:
                status = StatusCodes.Status500InternalServerError;
                title  = "Internal Server Error";
                type   = "https://httpstatuses.com/500";
                break;
        }

        // log ringkas + attach CorrelationId kalau ada
        _logger.LogError(exception, "Unhandled exception: {Message}", exception.Message);

        var pd = new ProblemDetails
        {
            Status = status,
            Title  = title,
            Type   = type,
            Detail = ShouldExposeDetail(status) ? exception.Message : null,
            Instance = httpContext.Request.Path
        };

        if (extensions is Dictionary<string, object?> ext)
            foreach (var kv in ext) pd.Extensions[kv.Key] = kv.Value;

        httpContext.Response.StatusCode  = status;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(pd);
        return true;
    }

    private static bool ShouldExposeDetail(int status)
        => status is >= 400 and < 500; // di 4xx boleh expose detail singkat
}
