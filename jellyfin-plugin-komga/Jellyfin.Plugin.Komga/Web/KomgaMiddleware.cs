using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Komga.Web;

public partial class KomgaMiddleware
{
    private const string UiResourcePrefix = "Jellyfin.Plugin.Komga.Web.Assets.ui.";
    private const string InjectJsResource = "Jellyfin.Plugin.Komga.Web.Assets.komga-jf-inject.js";
    private const string InjectScriptTag = "<script src=\"/komga/komga-jf-inject.js\" defer></script>";

    private readonly RequestDelegate _next;
    private readonly ILogger<KomgaMiddleware> _logger;
    private readonly Assembly _assembly;
    private readonly Dictionary<string, string> _uiResources;
    private readonly FileExtensionContentTypeProvider _contentTypeProvider = new();

    public KomgaMiddleware(RequestDelegate next, ILogger<KomgaMiddleware> logger)
    {
        _next = next;
        _logger = logger;
        _assembly = typeof(KomgaMiddleware).Assembly;

        _contentTypeProvider.Mappings[".woff2"] = "font/woff2";
        _contentTypeProvider.Mappings[".webmanifest"] = "application/manifest+json";

        _uiResources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var resName in _assembly.GetManifestResourceNames())
        {
            if (resName.StartsWith(UiResourcePrefix, StringComparison.Ordinal))
            {
                var rel = resName[UiResourcePrefix.Length..];
                _uiResources[rel] = resName;
            }
        }
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        // Redirect /komga -> /komga/
        if (string.Equals(path, "/komga", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Redirect("/komga/" + context.Request.QueryString);
            return;
        }

        // Serve sidebar metadata endpoint without requiring auth
        if (string.Equals(path, "/komga/api/plugin/sidebar-meta", StringComparison.OrdinalIgnoreCase))
        {
            var label = Plugin.Instance?.Configuration.SidebarLabel ?? "漫画 / Komga";
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new { label })).ConfigureAwait(false);
            return;
        }

        // Serve sidebar injection JS
        if (string.Equals(path, "/komga/komga-jf-inject.js", StringComparison.OrdinalIgnoreCase))
        {
            await ServeEmbeddedResourceAsync(context, InjectJsResource, "application/javascript; charset=utf-8", cache: false).ConfigureAwait(false);
            return;
        }

        // Serve next-ui static assets & SPA fallback under /komga/ (excluding /komga/api/**, /komga/sse/**, /komga/actuator/**)
        if (path.StartsWith("/komga/", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/komga/api/", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/komga/sse/", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/komga/actuator/", StringComparison.OrdinalIgnoreCase))
        {
            var subPath = path["/komga/".Length..].TrimStart('/');
            if (string.IsNullOrEmpty(subPath) || string.Equals(subPath, "index.html", StringComparison.OrdinalIgnoreCase))
            {
                await ServeIndexHtmlAsync(context).ConfigureAwait(false);
                return;
            }

            // EmbeddedResource names convert '/' to '.' and '-' in folder names to '_' in MSBuild
            var resourceKey = ResolveResourceName(subPath);
            if (resourceKey is not null)
            {
                if (!_contentTypeProvider.TryGetContentType(subPath, out var contentType))
                {
                    contentType = "application/octet-stream";
                }
                var isAsset = subPath.StartsWith("assets/", StringComparison.OrdinalIgnoreCase);
                await ServeEmbeddedResourceAsync(context, resourceKey, contentType, cache: isAsset).ConfigureAwait(false);
                return;
            }

            // If requesting a static extension that doesn't exist, return 404; otherwise SPA fallback to index.html
            if (Path.HasExtension(subPath))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await ServeIndexHtmlAsync(context).ConfigureAwait(false);
            return;
        }

        // Inject Komga entry script into Jellyfin Web index.html
        if (Plugin.Instance?.Configuration.InjectSidebarEntry != false && IsJellyfinWebIndexRequest(path))
        {
            await HandleJellyfinIndexInjectionAsync(context).ConfigureAwait(false);
            return;
        }

        await _next(context).ConfigureAwait(false);
    }

    private string? ResolveResourceName(string subPath)
    {
        var dotted = subPath.Replace('/', '.');
        if (_uiResources.TryGetValue(dotted, out var exact))
        {
            return exact;
        }

        // Handle MSBuild folder sanitization (hyphens in directory segments become underscores)
        var segments = subPath.Split('/');
        if (segments.Length > 1)
        {
            for (var i = 0; i < segments.Length - 1; i++)
            {
                segments[i] = segments[i].Replace('-', '_');
            }
            var sanitized = string.Join('.', segments);
            if (_uiResources.TryGetValue(sanitized, out var found))
            {
                return found;
            }
        }

        return null;
    }

    private async Task ServeEmbeddedResourceAsync(HttpContext context, string resourceName, string contentType, bool cache)
    {
        using var stream = _assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = contentType;
        context.Response.Headers.CacheControl = cache
            ? "public, max-age=31536000, immutable"
            : "no-store, no-cache";
        await stream.CopyToAsync(context.Response.Body).ConfigureAwait(false);
    }

    private async Task ServeIndexHtmlAsync(HttpContext context)
    {
        if (!_uiResources.TryGetValue("index.html", out var indexRes))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync("Komga UI assets are not bundled.").ConfigureAwait(false);
            return;
        }

        using var stream = _assembly.GetManifestResourceStream(indexRes);
        if (stream is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var html = await reader.ReadToEndAsync().ConfigureAwait(false);

        // Rewrite Thymeleaf/root base URLs to /komga/
        html = BaseUrlScriptRegex().Replace(html, "window.resourceBaseUrl = '/komga/';");
        html = RootAttrRegex().Replace(html, "$1=\"/komga/$2\"");

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, no-cache";
        await context.Response.WriteAsync(html, Encoding.UTF8).ConfigureAwait(false);
    }

    private static bool IsJellyfinWebIndexRequest(string path)
    {
        return string.Equals(path, "/web/index.html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/web/", StringComparison.OrdinalIgnoreCase);
    }

    private async Task HandleJellyfinIndexInjectionAsync(HttpContext context)
    {
        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        // Avoid gzipped upstream response so we can inspect/rewrite plain HTML safely
        var originalAcceptEncoding = context.Request.Headers.AcceptEncoding;
        context.Request.Headers.Remove("Accept-Encoding");

        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            if (originalAcceptEncoding.Count > 0)
            {
                context.Request.Headers.AcceptEncoding = originalAcceptEncoding;
            }
        }

        buffer.Position = 0;
        var contentType = context.Response.ContentType ?? string.Empty;
        if (context.Response.StatusCode == StatusCodes.Status200OK &&
            contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = new StreamReader(buffer, Encoding.UTF8, leaveOpen: true);
            var html = await reader.ReadToEndAsync().ConfigureAwait(false);

            if (!html.Contains("komga-jf-inject.js", StringComparison.OrdinalIgnoreCase))
            {
                var idx = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    html = html.Insert(idx, InjectScriptTag);
                }
            }

            var bytes = Encoding.UTF8.GetBytes(html);
            context.Response.ContentLength = bytes.Length;
            context.Response.Body = originalBody;
            await originalBody.WriteAsync(bytes).ConfigureAwait(false);
            return;
        }

        context.Response.Body = originalBody;
        buffer.Position = 0;
        await buffer.CopyToAsync(originalBody).ConfigureAwait(false);
    }

    [GeneratedRegex(@"window\.resourceBaseUrl\s*=\s*[^;\n]+;?", RegexOptions.Compiled)]
    private static partial Regex BaseUrlScriptRegex();

    [GeneratedRegex(@"(href|src|content)=""/(?!komga/)([^""]+)""", RegexOptions.Compiled)]
    private static partial Regex RootAttrRegex();
}
