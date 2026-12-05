using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.Komga.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

[ApiController]
public abstract class KomgaControllerBase : ControllerBase
{
    public static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    protected KomgaAuthService AuthService { get; }

    protected KomgaControllerBase(KomgaAuthService authService)
    {
        AuthService = authService;
    }

    // Override MVC Ok/BadRequest/Unauthorized/StatusCode helpers so Komga API responses always serialize
    // as camelCase JSON instead of Jellyfin's global PascalCaseJsonProfileFormatter.
    protected new IActionResult Ok(object? value) =>
        new JsonResult(value, CamelCaseJsonOptions) { StatusCode = StatusCodes.Status200OK };

    protected new IActionResult BadRequest(object? error) =>
        new JsonResult(error, CamelCaseJsonOptions) { StatusCode = StatusCodes.Status400BadRequest };

    protected new IActionResult Unauthorized(object? value) =>
        new JsonResult(value, CamelCaseJsonOptions) { StatusCode = StatusCodes.Status401Unauthorized };

    protected new IActionResult StatusCode(int statusCode, object? value) =>
        new JsonResult(value, CamelCaseJsonOptions) { StatusCode = statusCode };

    protected async Task<(KomgaAuthResult? Auth, IActionResult? ErrorResult)> RequireAuthAsync(bool requireAdmin = false)
    {
        var auth = await AuthService.AuthenticateAsync(HttpContext).ConfigureAwait(false);
        if (auth is null)
        {
            // Trigger OkHttp Basic authenticator for Tachiyomi/Mihon while avoiding browser Basic auth popups for next-ui (XHR)
            if (!string.Equals(Request.Headers["X-Requested-With"].ToString(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
            {
                Response.Headers["WWW-Authenticate"] = "Basic realm=\"Komga\"";
            }
            return (null, Unauthorized(new { message = "Jellyfin authentication required" }));
        }

        if (requireAdmin && !auth.IsAdmin)
        {
            return (null, StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin role required" }));
        }

        return (auth, null);
    }

    protected static List<string> ExtractQueryStringList(Microsoft.AspNetCore.Http.IQueryCollection query, string key)
    {
        if (!query.TryGetValue(key, out var values)) return new List<string>();
        return values
            .SelectMany(v => (v ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(v => !string.IsNullOrEmpty(v))
            .ToList();
    }

    protected static (int Page, int Size, bool Unpaged) ExtractPaging(Microsoft.AspNetCore.Http.IQueryCollection query, int defaultSize = 20)
    {
        var unpaged = query.TryGetValue("unpaged", out var up) && bool.TryParse(up.FirstOrDefault(), out var ub) && ub;
        var page = query.TryGetValue("page", out var p) && int.TryParse(p.FirstOrDefault(), out var pi) ? Math.Max(0, pi) : 0;
        var size = query.TryGetValue("size", out var s) && int.TryParse(s.FirstOrDefault(), out var si) ? Math.Clamp(si, 1, 2000) : defaultSize;
        return (page, size, unpaged);
    }

    protected static List<string> ExtractSort(Microsoft.AspNetCore.Http.IQueryCollection query)
    {
        if (!query.TryGetValue("sort", out var values)) return new List<string>();
        return values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).ToList();
    }
}
