using System.Net;
using Microsoft.Extensions.Options;


namespace TeamPlanner.Api.Hosting;

/// <summary>Answers 503 "being updated" while maintenance mode is on (docs/deployment.md).</summary>
public sealed class MaintenanceModeMiddleware(RequestDelegate next, IOptionsMonitor<MaintenanceOptions> options, IOptions<InstallationOptions> installation)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (options.CurrentValue.Enabled && !context.Request.Path.StartsWithSegments("/health"))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = "600";
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                await context.Response.WriteAsJsonAsync(new ApiError("maintenance"));
            }
            else
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(MaintenancePage(installation.Value.Name));
            }

            return;
        }

        await next(context);
    }

    private static string MaintenancePage(string appName)
    {
        var name = WebUtility.HtmlEncode(appName);
        return "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">" +
            $"<title>{name}</title><body style=\"font-family:system-ui;margin:3rem;color:#1a2530\">" +
            $"<h1 style=\"color:#003d7a\">{name} is being updated</h1><p>Please try again in a few minutes.</p></body></html>";
    }
}

/// <summary>
/// CSRF protection for the cookie session: state-changing API requests must carry the
/// <c>X-TP-Client</c> header. Browsers do not let other sites set custom headers on cross-site
/// requests without a CORS preflight, which Team Planner never allows.
/// </summary>
public sealed class ClientHeaderMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-TP-Client";

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var unsafeMethod = !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));
        if (unsafeMethod && context.Request.Path.StartsWithSegments("/api") && !context.Request.Headers.ContainsKey(HeaderName))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new ApiError("missing_client_header"));
            return;
        }

        await next(context);
    }
}

/// <summary>Security headers for every response (API and web client).</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IOptions<FileStorageOptions> files)
{
    private readonly string _policy = Policy(files.Value);

    /// <summary>The Content-Security-Policy; only the own origin and the blob storage (attachments) are allowed.</summary>
    public static string Policy(FileStorageOptions files)
    {
        var storage = files.Provider == "AzureBlob"
            ? Uri.TryCreate(files.BlobServiceUri, UriKind.Absolute, out var uri) ? " " + uri.GetLeftPart(UriPartial.Authority) : " https:"
            : "";
        return $"default-src 'self'; img-src 'self' data: blob:{storage}; style-src 'self' 'unsafe-inline'; " +
               $"connect-src 'self'{storage}; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    }

    public Task InvokeAsync(HttpContext context)
    {
        var h = context.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Permissions-Policy"] = "camera=(), geolocation=(), microphone=()";
        h.ContentSecurityPolicy = _policy;
        return next(context);
    }
}

/// <summary>The deployed build, shown at <c>/health/version</c>.</summary>
public static class AppVersion
{
    /// <summary>Version and commit, e.g. <c>1.0.0+3f2a9c1…</c> (set by the build from git).</summary>
    public static string Current { get; } =
        System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(AppVersion).Assembly)
            ?.InformationalVersion ?? "unknown";
}
