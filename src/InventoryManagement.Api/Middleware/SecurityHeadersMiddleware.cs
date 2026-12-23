namespace InventoryManagement.Api.Middleware;

/// <summary>
/// Adds baseline security headers to every response produced by the API.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;

            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

            // Swagger UI serves its own scripts and styles in Development.
            if (!context.Request.Path.StartsWithSegments("/swagger"))
            {
                headers["Content-Security-Policy"] =
                    "default-src 'none'; frame-ancestors 'none'";
            }

            return Task.CompletedTask;
        });

        await next(context);
    }
}
