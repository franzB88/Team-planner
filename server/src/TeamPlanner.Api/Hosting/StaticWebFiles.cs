using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;

namespace TeamPlanner.Api.Hosting;

/// <summary>
/// How the built web client (wwwroot) is served. The script and style files are large (about
/// 900 KB) and App Service on Linux does not compress responses, so the web build writes a
/// Brotli (<c>.br</c>) and a gzip (<c>.gz</c>) copy next to each text file
/// (web/scripts/compress.mjs) and this class picks the smallest one the browser accepts.
/// On a phone over 4G this is the largest part of opening Team Planner for the first time
/// (docs/pdf-viewer.md, Performance).
/// </summary>
public static class StaticWebFiles
{
    /// <summary>Files under /assets carry a content hash in their name and never change.</summary>
    public const string ImmutableCacheControl = "public, max-age=31536000, immutable";

    private static readonly FileExtensionContentTypeProvider Types = new();

    /// <summary>Options for <c>UseStaticFiles</c> and the fallback to index.html.</summary>
    public static StaticFileOptions Options() => new()
    {
        ContentTypeProvider = new PrecompressedContentTypeProvider(),
        OnPrepareResponse = context =>
        {
            var headers = context.Context.Response.Headers;
            // The start page names the current script and style files (their names change with
            // every build), so a browser must ask for it again each time; otherwise it keeps
            // showing the old version after an update. The same holds for the service worker of
            // the installed web app and its list of files.
            if (AlwaysAskAgain(context.File.Name)) headers.CacheControl = "no-cache";
            else if (context.Context.Request.Path.StartsWithSegments("/assets")) headers.CacheControl = ImmutableCacheControl;

            var encoding = EncodingOf(context.File.Name);
            if (encoding is not null)
            {
                headers.ContentEncoding = encoding;
                headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
            }
        },
    };

    /// <summary>
    /// Points the request at the <c>.br</c> or <c>.gz</c> copy of a web client file when the
    /// browser accepts that encoding and the copy exists. API and file download paths are left
    /// alone. Placed before <c>UseStaticFiles</c>.
    /// </summary>
    public static IApplicationBuilder UsePrecompressedWebFiles(this IApplicationBuilder app, IFileProvider files)
    {
        return app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            {
                var path = request.Path.Value;
                if (path is { Length: > 1 } && !request.Path.StartsWithSegments("/api") && Path.HasExtension(path))
                {
                    var chosen = Choose(request.Headers.AcceptEncoding.ToString(), path, files);
                    if (chosen is not null) request.Path = chosen;
                }
                // Client-side routes and "/" fall back to index.html, served plain (about 2 KB).
            }
            await next(context);
        });
    }

    /// <summary>The compressed copy to serve, or null to serve the file as it is.</summary>
    public static string? Choose(string acceptEncoding, string path, IFileProvider files)
    {
        foreach (var (token, suffix) in new[] { ("br", ".br"), ("gzip", ".gz") })
        {
            if (Accepts(acceptEncoding, token) && files.GetFileInfo(path + suffix).Exists) return path + suffix;
        }
        return null;
    }

    /// <summary>True if the Accept-Encoding header allows the encoding (q=0 forbids it).</summary>
    public static bool Accepts(string acceptEncoding, string token)
    {
        foreach (var part in acceptEncoding.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var pieces = part.Split(';', StringSplitOptions.TrimEntries);
            if (!string.Equals(pieces[0], token, StringComparison.OrdinalIgnoreCase)) continue;
            var forbidden = pieces.Skip(1).Any(p => p.Replace(" ", "", StringComparison.Ordinal) is "q=0" or "q=0.0" or "q=0.00" or "q=0.000");
            return !forbidden;
        }
        return false;
    }

    /// <summary>Files whose content changes with every build under the same name.</summary>
    public static bool AlwaysAskAgain(string fileName) =>
        fileName.StartsWith("index.html", StringComparison.Ordinal)
        || fileName.StartsWith("sw.js", StringComparison.Ordinal)
        || fileName.StartsWith("offline.json", StringComparison.Ordinal);

    private static string? EncodingOf(string fileName) =>
        fileName.EndsWith(".br", StringComparison.Ordinal) ? "br"
        : fileName.EndsWith(".gz", StringComparison.Ordinal) ? "gzip"
        : null;

    /// <summary>
    /// Media type of <c>app.js.br</c> is the one of <c>app.js</c>; the content encoding is set
    /// separately. Without this the static file middleware would refuse the unknown extension.
    /// </summary>
    private sealed class PrecompressedContentTypeProvider : IContentTypeProvider
    {
        public bool TryGetContentType(string subpath, out string contentType)
        {
            var inner = EncodingOf(subpath) is null ? subpath : subpath[..^3];
            return Types.TryGetContentType(inner, out contentType!);
        }
    }
}
