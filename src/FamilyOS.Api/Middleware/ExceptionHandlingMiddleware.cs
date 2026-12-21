using System.Net;
using System.Text.Json;
using FamilyOS.Api.Observability;
using FamilyOS.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Middleware;

public sealed class ExceptionHandlingMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await WriteErrorAsync(context, ex);
        }
    }

    private async Task WriteErrorAsync(HttpContext context, Exception ex)
    {
        var (status, title, detail) = Map(ex);

        if (ex is DbUpdateConcurrencyException concurrency)
        {
            // Identify which row EF failed to update without logging entity payloads or personal data.
            var failedEntries = concurrency.Entries.Select(entry =>
            {
                var key = entry.Metadata.FindPrimaryKey();
                var keyValues = key is null
                    ? "unknown"
                    : string.Join(", ", key.Properties.Select(property =>
                        $"{property.Name}={entry.Property(property.Name).CurrentValue ?? "null"}"));
                var modifiedProperties = string.Join(", ",
                    entry.Properties.Where(property => property.IsModified)
                        .Select(property => property.Metadata.Name));
                return new
                {
                    Entity = entry.Metadata.ClrType.Name,
                    Key = keyValues,
                    State = entry.State.ToString(),
                    ModifiedProperties = modifiedProperties
                };
            }).ToArray();

            _logger.LogError(concurrency,
                "EF concurrency conflict. Method={Method} Path={Path} FailedEntries={@FailedEntries}",
                context.Request.Method, TelemetryRedactor.RedactPath(context.Request.Path.Value), failedEntries);
        }
        else
        {
            _logger.LogError(ex, "Unhandled exception {StatusCode} {Method} {Path}",
                status, context.Request.Method, TelemetryRedactor.RedactPath(context.Request.Path.Value));
        }

        // 5xx → PostHog (when configured)
        if ((int)status >= 500)
        {
            try
            {
                var reporter = context.RequestServices.GetService<IPostHogErrorReporter>();
                if (reporter is not null)
                    await reporter.CaptureExceptionAsync(ex, context);
            }
            catch
            {
                /* never fail the response path */
            }
        }

        context.Response.ContentType = "application/problem+json";
        context.Response.StatusCode = (int)status;

        var problem = new Dictionary<string, object?>
        {
            ["type"] = $"https://httpstatuses.com/{(int)status}",
            ["title"] = title,
            ["status"] = (int)status,
            ["detail"] = detail,
            ["instance"] = TelemetryRedactor.RedactPath(context.Request.Path.Value),
            ["traceId"] = context.TraceIdentifier
        };

        if (ex is ValidationException ve && ve.Errors is { Count: > 0 })
            problem["errors"] = ve.Errors;

        if (_env.IsDevelopment())
        {
            problem["exception"] = ex.GetType().Name;
            problem["debugDetail"] = ex.GetBaseException().Message;
            if (ex is DbUpdateConcurrencyException debugConcurrency)
            {
                problem["debugEntries"] = debugConcurrency.Entries.Select(entry =>
                {
                    var key = entry.Metadata.FindPrimaryKey();
                    var keyValues = key is null
                        ? "unknown"
                        : string.Join(", ", key.Properties.Select(property =>
                            $"{property.Name}={entry.Property(property.Name).CurrentValue ?? "null"}"));
                    return new
                    {
                        entity = entry.Metadata.ClrType.Name,
                        key = keyValues,
                        state = entry.State.ToString(),
                        modifiedProperties = entry.Properties
                            .Where(property => property.IsModified)
                            .Select(property => property.Metadata.Name)
                            .ToArray()
                    };
                }).ToArray();
            }
        }

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem, JsonOptions));
    }

    private static (HttpStatusCode status, string title, string detail) Map(Exception ex) => ex switch
    {
        DbUpdateConcurrencyException => (HttpStatusCode.Conflict, "Task Changed", "This item changed before your action could be saved. Refresh the list and try again."),
        NotFoundException nfe => (HttpStatusCode.NotFound, "Not Found", nfe.Message),
        ForbiddenException fe => (HttpStatusCode.Forbidden, "Forbidden", fe.Message),
        UnauthorizedException ue => (HttpStatusCode.Unauthorized, "Unauthorized", ue.Message),
        ValidationException ve => (HttpStatusCode.BadRequest, "Validation Error", ve.Message),
        DomainException de => (HttpStatusCode.Conflict, "Domain Rule Violation", de.Message),
        UnauthorizedAccessException => (HttpStatusCode.Unauthorized, "Unauthorized", "Authentication required."),
        _ => (HttpStatusCode.InternalServerError, "Internal Server Error",
            "An unexpected error occurred. Reference the traceId when contacting support.")
    };
}
