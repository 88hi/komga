using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediaBrowser.Common.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Komga.Web;

public partial class KomgaMiddleware
{
    private const string UiResourcePrefix = "Jellyfin.Plugin.Komga.Web.Assets.ui.";
    private const string InjectJsResource = "Jellyfin.Plugin.Komga.Web.Assets.komga-jf-inject.js";
    private const string InjectScriptTag = "<script src=\"/komga/komga-jf-inject.js\" defer></script>";
    private static readonly Guid KomgaPluginGuid = Guid.Parse("8f4a7e3b-5c2d-4e9a-9f1b-6d2c3a4e5f01");

    private readonly RequestDelegate _next;
    private readonly IApplicationPaths _appPaths;
    private readonly ILogger<KomgaMiddleware> _logger;
    private readonly Assembly _assembly;
    private readonly Dictionary<string, string> _uiResources;
    private readonly FileExtensionContentTypeProvider _contentTypeProvider = new();

    public KomgaMiddleware(RequestDelegate next, IApplicationPaths appPaths, ILogger<KomgaMiddleware> logger)
    {
        _next = next;
        _appPaths = appPaths;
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

        // Serve sidebar/nav entry metadata endpoint without requiring auth
        if (string.Equals(path, "/komga/api/plugin/sidebar-meta", StringComparison.OrdinalIgnoreCase))
        {
            var cfg = Plugin.Instance?.Configuration;
            var label = cfg?.SidebarLabel ?? "漫画 / Komga";
            var placement = cfg?.EntryPlacement ?? "right";
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { label, placement })).ConfigureAwait(false);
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

            // Rewrite manifest.json so Chrome/Edge PWA "Install Komga" uses /komga/ scope (standalone frameless popups)
            if (string.Equals(subPath, "manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                await ServeManifestJsonAsync(context).ConfigureAwait(false);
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

        // Short-circuit local PackageInfo for Dashboard -> Plugins -> Komga so Jellyfin Web never fails querying external repositories
        if (IsKomgaPackageLookup(context, path))
        {
            await ServeLocalPackageInfoAsync(context).ConfigureAwait(false);
            return;
        }

        // Serve Jellyfin Web index.html directly with Komga entry script injected
        if (HttpMethods.IsGet(context.Request.Method)
            && Plugin.Instance?.Configuration.InjectSidebarEntry != false
            && IsJellyfinWebIndexRequest(path))
        {
            if (await TryServeInjectedJellyfinIndexAsync(context).ConfigureAwait(false))
            {
                return;
            }
        }

        await _next(context).ConfigureAwait(false);
    }

    private static bool IsKomgaPackageLookup(HttpContext context, string path)
    {
        if (!HttpMethods.IsGet(context.Request.Method)) return false;
        if (string.Equals(path, "/Packages/Komga", StringComparison.OrdinalIgnoreCase)) return true;

        if (path.StartsWith("/Packages/", StringComparison.OrdinalIgnoreCase) &&
            context.Request.Query.TryGetValue("assemblyGuid", out var guidRaw) &&
            Guid.TryParse(guidRaw.FirstOrDefault(), out var guid) &&
            guid == KomgaPluginGuid)
        {
            return true;
        }

        return false;
    }

    private static async Task ServeLocalPackageInfoAsync(HttpContext context)
    {
        var version = Plugin.Instance?.Version.ToString() ?? "1.0.0.0";
        var payload = new
        {
            name = Plugin.Instance?.Name ?? "Komga",
            description = Plugin.Instance?.Description ?? "原生 C# 漫画/杂志管理与在线阅读插件（复用 Jellyfin 账号、权限与 Books 媒体库，内置 Komga Next-UI 与原生阅读器）。",
            overview = "在 Jellyfin 内提供完整的 Komga 风格漫画书架、阅读列表、合集与在线阅读器",
            owner = "komga-jellyfin",
            category = "General",
            guid = KomgaPluginGuid.ToString("D"),
            versions = new[]
            {
                new
                {
                    version,
                    VersionNumber = version,
                    targetAbi = "12.0.0.0",
                    changelog = "原生 C# Jellyfin 12+ 插件：CBZ/CBR 扫描、Collections、ReadLists、页码级进度、Vue 3 阅读器。",
                    timestamp = "2026-12-02T00:00:00Z",
                    repositoryName = "Local Manual Install",
                    repositoryUrl = "https://github.com/88hi/komga/tree/feat/jellyfin-plugin",
                }
            }
        };

        var jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, no-cache";
        context.Response.ContentLength = jsonBytes.Length;
        await context.Response.Body.WriteAsync(jsonBytes).ConfigureAwait(false);
    }

    internal string? ResolveResourceName(string subPath)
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

    internal static string TransformIndexHtml(string html)
    {
        html = BaseUrlScriptRegex().Replace(html, "window.resourceBaseUrl = '/komga/';");
        html = RootAttrRegex().Replace(html, "$1=\"/komga/$2\"");
        return html;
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

    private async Task ServeManifestJsonAsync(HttpContext context)
    {
        if (!_uiResources.TryGetValue("manifest.json", out var manifestRes))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        using var stream = _assembly.GetManifestResourceStream(manifestRes);
        if (stream is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var json = await reader.ReadToEndAsync().ConfigureAwait(false);
        json = json.Replace("\"start_url\": \".\"", "\"start_url\": \"/komga/\", \"scope\": \"/komga/\", \"id\": \"/komga/\"");

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/manifest+json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, no-cache";
        await context.Response.WriteAsync(json, Encoding.UTF8).ConfigureAwait(false);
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
        var html = TransformIndexHtml(await reader.ReadToEndAsync().ConfigureAwait(false));

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, no-cache";
        await context.Response.WriteAsync(html, Encoding.UTF8).ConfigureAwait(false);
    }

    private static bool IsJellyfinWebIndexRequest(string path)
    {
        return string.Equals(path, "/web/index.html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/web/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/index.html", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> TryServeInjectedJellyfinIndexAsync(HttpContext context)
    {
        try
        {
            var webPath = _appPaths.WebPath;
            if (string.IsNullOrWhiteSpace(webPath))
            {
                return false;
            }

            var indexPath = Path.Combine(webPath, "index.html");
            if (!File.Exists(indexPath))
            {
                return false;
            }

            var html = await File.ReadAllTextAsync(indexPath, Encoding.UTF8).ConfigureAwait(false);
            if (!html.Contains("komga-jf-inject.js", StringComparison.OrdinalIgnoreCase))
            {
                var idx = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                html = idx >= 0 ? html.Insert(idx, InjectScriptTag) : html + InjectScriptTag;
            }

            var bytes = Encoding.UTF8.GetBytes(html);
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store, no-cache";
            context.Response.ContentLength = bytes.Length;
            await context.Response.Body.WriteAsync(bytes).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to serve injected Jellyfin web index.html");
            return false;
        }
    }

    [GeneratedRegex(@"window\.resourceBaseUrl\s*=\s*[^;\n]+;?", RegexOptions.Compiled)]
    private static partial Regex BaseUrlScriptRegex();

    [GeneratedRegex(@"(href|src|content)=""/(?!komga/)([^""]+)""", RegexOptions.Compiled)]
    private static partial Regex RootAttrRegex();
}
