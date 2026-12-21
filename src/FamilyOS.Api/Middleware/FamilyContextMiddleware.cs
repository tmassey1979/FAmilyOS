using FamilyOS.Api.Observability;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using FamilyOS.Application.Interfaces;

namespace FamilyOS.Api.Middleware;

/// <summary>
/// After authentication, resolve User → FamilyMember → Role into ICurrentUserService.
/// </summary>
public sealed class FamilyContextMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<FamilyContextMiddleware> _logger;

    public FamilyContextMiddleware(RequestDelegate next, ILogger<FamilyContextMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ICurrentUserService currentUser)
    {
        var elapsed = Stopwatch.StartNew();
        var authenticated = context.User.Identity?.IsAuthenticated == true;
        _logger.LogInformation(
            "Request pipeline: family context entered. Method={Method} Path={Path} Authenticated={Authenticated} TraceId={TraceId}",
            context.Request.Method, TelemetryRedactor.RedactPath(context.Request.Path.Value), authenticated, context.TraceIdentifier);

        // ExceptionHandlingMiddleware wraps this middleware and may set the final
        // response status only after this middleware unwinds. Log from OnStarting so
        // the recorded status reflects the actual HTTP response (for example, 500).
        context.Response.OnStarting(() =>
        {
            _logger.LogInformation(
                "Request pipeline: family context completed in {ElapsedMs}ms. StatusCode={StatusCode} TraceId={TraceId}",
                elapsed.Elapsed.TotalMilliseconds, context.Response.StatusCode, context.TraceIdentifier);
            return Task.CompletedTask;
        });

        try
        {
            if (authenticated)
            {
                var load = Stopwatch.StartNew();
                await currentUser.EnsureLoadedAsync(context.RequestAborted);
                _logger.LogInformation(
                    "Request pipeline: family context loaded in {ElapsedMs}ms. HasUser={HasUser} HasFamily={HasFamily} TraceId={TraceId}",
                    load.Elapsed.TotalMilliseconds, currentUser.UserId.HasValue, currentUser.FamilyId.HasValue, context.TraceIdentifier);
            }

            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Request pipeline: family context/downstream failed after {ElapsedMs}ms. TraceId={TraceId}",
                elapsed.Elapsed.TotalMilliseconds, context.TraceIdentifier);
            throw;
        }
    }
}
