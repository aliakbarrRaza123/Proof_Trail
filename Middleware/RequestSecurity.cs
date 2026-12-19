using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace ProofTrail.Middleware;

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(()=>{
            var headers=context.Response.Headers;
            headers["X-Content-Type-Options"]="nosniff";
            headers["Referrer-Policy"]="strict-origin-when-cross-origin";
            headers["X-Frame-Options"]="DENY";
            headers["Permissions-Policy"]="camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            headers["Content-Security-Policy"]="default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
public static class RequestSecurity
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<SecurityHeadersMiddleware>();

    // Never emit route values, query strings or arbitrary unmatched paths.
    public static string SafePath(HttpContext context)
    {
        var endpoint=context.GetEndpoint();
        if(endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() is {} action)
            return $"/{action.ControllerName}/{action.ActionName}";
        if(endpoint?.Metadata.GetMetadata<PageActionDescriptor>() is {} page)
            return $"/{page.AreaName}{page.ViewEnginePath}";
        return (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? "/[static-or-unmatched]";
    }
}
public sealed class RequestLogMiddleware(RequestDelegate next,ILogger<RequestLogMiddleware> log)
{
    public async Task InvokeAsync(HttpContext context)
    {
        long start=Stopwatch.GetTimestamp();
        context.Response.OnCompleted(()=>{
            log.LogInformation("{Method} {Path} {Status} {ElapsedMs:F1}ms user={UserId}",
                context.Request.Method,RequestSecurity.SafePath(context),context.Response.StatusCode,
                Stopwatch.GetElapsedTime(start).TotalMilliseconds,context.User.FindFirstValue(ClaimTypes.NameIdentifier));
            return Task.CompletedTask;
        });
        await next(context);
    }
}
