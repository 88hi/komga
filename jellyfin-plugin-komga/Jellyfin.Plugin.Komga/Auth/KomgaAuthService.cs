using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Data.Queries;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Security;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Komga.Auth;

public sealed class KomgaAuthResult
{
    public required User JellyfinUser { get; init; }
    public required UserDto KomgaUser { get; init; }
    public required bool IsAdmin { get; init; }
    public required bool CanDownload { get; init; }
    public required HashSet<string> AllowedLibraryIds { get; init; }
    public required bool AllLibrariesAllowed { get; init; }
    public string? Token { get; init; }
}

public partial class KomgaAuthService
{
    public const string TokenCookieName = "KOMGA_JF_TOKEN";
    private static readonly ConcurrentDictionary<string, (Guid UserId, DateTime ExpiresUtc)> BasicAuthCache = new(StringComparer.Ordinal);
    private static readonly TimeSpan BasicAuthCacheTtl = TimeSpan.FromMinutes(5);

    private readonly IAuthorizationContext _authorizationContext;
    private readonly IAuthenticationManager _authenticationManager;
    private readonly IDeviceManager _deviceManager;
    private readonly ISessionManager _sessionManager;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly KomgaDb _db;
    private readonly ILogger<KomgaAuthService> _logger;

    public KomgaAuthService(
        IAuthorizationContext authorizationContext,
        IAuthenticationManager authenticationManager,
        IDeviceManager deviceManager,
        ISessionManager sessionManager,
        IUserManager userManager,
        ILibraryManager libraryManager,
        KomgaDb db,
        ILogger<KomgaAuthService> logger)
    {
        _authorizationContext = authorizationContext;
        _authenticationManager = authenticationManager;
        _deviceManager = deviceManager;
        _sessionManager = sessionManager;
        _userManager = userManager;
        _libraryManager = libraryManager;
        _db = db;
        _logger = logger;
    }

    public async Task<KomgaAuthResult?> AuthenticateAsync(HttpContext httpContext, bool setCookieIfHeaderPresent = true)
    {
        User? user = null;
        string? token = null;

        try
        {
            var authInfo = await _authorizationContext.GetAuthorizationInfo(httpContext).ConfigureAwait(false);
            if (authInfo.IsAuthenticated && authInfo.User is not null)
            {
                user = authInfo.User;
                token = authInfo.Token;
            }
            else if (authInfo.IsAuthenticated && authInfo.IsApiKey)
            {
                user = GetPrimaryAdminUser();
                token = authInfo.Token;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "AuthorizationContext lookup failed");
        }

        // Fallback 1: HTTP Basic Auth (used by Tachiyomi / Mihon Komga extension with Jellyfin username & password)
        if (user is null && TryParseBasicAuth(httpContext.Request.Headers["Authorization"].ToString(), out var basicUser, out var basicPass))
        {
            user = await AuthenticateBasicAsync(basicUser, basicPass, httpContext).ConfigureAwait(false);
        }

        // Fallback 2: Token & X-API-Key extraction for Jellyfin 12+, Tachiyomi/Mihon X-API-Key, cookies (<img>/SSE), and query params
        if (user is null)
        {
            foreach (var candidate in ExtractCandidateTokens(httpContext))
            {
                var resolved = await ResolveUserByTokenAsync(candidate, httpContext).ConfigureAwait(false);
                if (resolved is not null)
                {
                    user = resolved;
                    token = candidate;
                    break;
                }
            }
        }

        if (user is null)
        {
            _logger.LogDebug("Komga request {Path} failed Jellyfin authentication", httpContext.Request.Path);
            return null;
        }

        if (setCookieIfHeaderPresent && !string.IsNullOrWhiteSpace(token))
        {
            var existingCookie = httpContext.Request.Cookies[TokenCookieName];
            if (!string.Equals(existingCookie, token, StringComparison.Ordinal))
            {
                httpContext.Response.Cookies.Append(
                    TokenCookieName,
                    token,
                    new CookieOptions
                    {
                        Path = "/komga",
                        HttpOnly = true,
                        SameSite = SameSiteMode.Lax,
                        IsEssential = true,
                    });
            }
        }

        return BuildAuthResult(user, token);
    }

    internal static bool TryParseBasicAuth(string? authorizationHeader, out string username, out string password)
    {
        username = string.Empty;
        password = string.Empty;
        if (string.IsNullOrWhiteSpace(authorizationHeader)) return false;
        if (!authorizationHeader.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return false;

        var encoded = authorizationHeader["Basic ".Length..].Trim();
        if (string.IsNullOrEmpty(encoded)) return false;

        try
        {
            var rawBytes = Convert.FromBase64String(encoded);
            var decoded = Encoding.UTF8.GetString(rawBytes);
            var sep = decoded.IndexOf(':');
            if (sep <= 0) return false;

            username = decoded[..sep];
            password = decoded[(sep + 1)..];
            return !string.IsNullOrWhiteSpace(username);
        }
        catch
        {
            return false;
        }
    }

    private async Task<User?> AuthenticateBasicAsync(string username, string password, HttpContext httpContext)
    {
        var cacheKey = ComputeBasicCacheKey(username, password);
        var now = DateTime.UtcNow;
        if (BasicAuthCache.TryGetValue(cacheKey, out var cached) && cached.ExpiresUtc > now)
        {
            var cachedUser = _userManager.GetUserById(cached.UserId);
            if (cachedUser is not null) return cachedUser;
        }

        try
        {
            var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var authenticated = await _userManager
                .AuthenticateUser(username, password, remoteIp, isUserSession: false)
                .ConfigureAwait(false);
            if (authenticated is not null)
            {
                BasicAuthCache[cacheKey] = (authenticated.Id, now.Add(BasicAuthCacheTtl));
                return authenticated;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Basic auth failed for user {Username}", username);
        }

        return null;
    }

    private static string ComputeBasicCacheKey(string username, string password)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{username.ToLowerInvariant()}\0{password}"));
        return Convert.ToHexString(hash);
    }

    private User? GetPrimaryAdminUser()
    {
        return _userManager.GetUsers().FirstOrDefault(u => HasPermission(u, PermissionKind.IsAdministrator))
            ?? _userManager.GetFirstUser();
    }

    private async Task<User?> ResolveUserByTokenAsync(string rawToken, HttpContext httpContext)
    {
        // 1. Primary Jellyfin 12 DB lookup via IDeviceManager (same source of truth as AuthorizationContext)
        try
        {
            var device = _deviceManager
                .GetDevices(new DeviceQuery { AccessToken = rawToken })
                .Items
                .FirstOrDefault();
            if (device is not null && device.UserId != Guid.Empty)
            {
                var user = _userManager.GetUserById(device.UserId);
                if (user is not null)
                {
                    return user;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DeviceManager token lookup failed");
        }

        // 2. Fallback to active in-memory session lookup
        try
        {
            var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
            var session = await _sessionManager
                .GetSessionByAuthenticationToken(rawToken, string.Empty, remoteIp)
                .ConfigureAwait(false);
            if (session is not null)
            {
                return _userManager.GetUserById(session.UserId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "SessionManager token lookup failed");
        }

        // 3. Fallback to Jellyfin API Keys (for Tachiyomi/Mihon X-API-Key header)
        try
        {
            var apiKeys = await _authenticationManager.GetApiKeys().ConfigureAwait(false);
            if (apiKeys.Any(k => string.Equals(k.AccessToken, rawToken, StringComparison.Ordinal)))
            {
                return GetPrimaryAdminUser();
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "API key lookup failed");
        }

        return null;
    }

    internal static IEnumerable<string> ExtractCandidateTokens(HttpContext httpContext)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // X-API-Key (Tachiyomi / Mihon Komga extension API key header)
        if (httpContext.Request.Headers.TryGetValue("X-API-Key", out var komgaApiKey))
        {
            var t = komgaApiKey.ToString().Trim();
            if (!string.IsNullOrEmpty(t) && seen.Add(t)) yield return t;
        }

        // Authorization: MediaBrowser Token="..." or Emby Token="..."
        if (httpContext.Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            var rawAuth = authHeader.ToString();
            var match = AuthHeaderTokenRegex().Match(rawAuth);
            if (match.Success)
            {
                var t = match.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(t) && seen.Add(t)) yield return t;
            }
        }

        if (httpContext.Request.Headers.TryGetValue("X-Emby-Token", out var embyToken))
        {
            var t = embyToken.ToString().Trim();
            if (!string.IsNullOrEmpty(t) && seen.Add(t)) yield return t;
        }

        if (httpContext.Request.Headers.TryGetValue("X-MediaBrowser-Token", out var mbToken))
        {
            var t = mbToken.ToString().Trim();
            if (!string.IsNullOrEmpty(t) && seen.Add(t)) yield return t;
        }

        if (httpContext.Request.Cookies.TryGetValue(TokenCookieName, out var cookieToken))
        {
            var t = cookieToken.Trim();
            if (!string.IsNullOrEmpty(t) && seen.Add(t)) yield return t;
        }

        if (httpContext.Request.Query.TryGetValue("ApiKey", out var apiKey) ||
            httpContext.Request.Query.TryGetValue("api_key", out apiKey))
        {
            var t = apiKey.ToString().Trim();
            if (!string.IsNullOrEmpty(t) && seen.Add(t)) yield return t;
        }
    }

    [GeneratedRegex(@"Token=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AuthHeaderTokenRegex();

    private KomgaAuthResult BuildAuthResult(User user, string? token)
    {
        var isAdmin = HasPermission(user, PermissionKind.IsAdministrator);
        var enableAllFolders = isAdmin || HasPermission(user, PermissionKind.EnableAllFolders);
        var canDownload = isAdmin || HasPermission(user, PermissionKind.EnableContentDownloading);

        var enabledFolders = GetPreferenceList(user, PreferenceKind.EnabledFolders);
        var blockedFolders = GetPreferenceList(user, PreferenceKind.BlockedMediaFolders);
        var allowedTags = GetPreferenceList(user, PreferenceKind.AllowedTags);
        var blockedTags = GetPreferenceList(user, PreferenceKind.BlockedTags);

        var komgaLibraries = _db.GetLibraries();
        var jfVirtualFolderIds = _libraryManager.GetVirtualFolders()
            .Where(vf => !string.IsNullOrWhiteSpace(vf.ItemId))
            .Select(vf => vf.ItemId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var allowedLibraryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var lib in komgaLibraries)
        {
            var libId = lib.Dto.Id;
            if (blockedFolders.Contains(libId, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (isAdmin || enableAllFolders)
            {
                allowedLibraryIds.Add(libId);
                continue;
            }

            // If library corresponds to a Jellyfin virtual folder, enforce Jellyfin's EnabledFolders;
            // manually added Komga libraries remain visible unless explicitly blocked.
            if (!jfVirtualFolderIds.Contains(libId) || enabledFolders.Contains(libId, StringComparer.OrdinalIgnoreCase))
            {
                allowedLibraryIds.Add(libId);
            }
        }

        var allAllowed = isAdmin || (komgaLibraries.Count > 0 && allowedLibraryIds.Count == komgaLibraries.Count) || (enableAllFolders && blockedFolders.Count == 0);

        var roles = new List<string> { "USER", "PAGE_STREAMING" };
        if (canDownload)
        {
            roles.Add("FILE_DOWNLOAD");
        }
        if (isAdmin)
        {
            roles.Add("ADMIN");
        }

        AgeRestrictionDto? ageRestriction = null;
        if (user.MaxParentalRatingScore.HasValue)
        {
            ageRestriction = new AgeRestrictionDto
            {
                Age = user.MaxParentalRatingScore.Value,
                Restriction = "ALLOW_ONLY",
            };
        }

        var komgaUser = new UserDto
        {
            Id = user.Id.ToString("D"),
            Email = user.Username,
            Roles = roles,
            SharedAllLibraries = allAllowed,
            SharedLibrariesIds = allowedLibraryIds.ToList(),
            LabelsAllow = allowedTags,
            LabelsExclude = blockedTags,
            AgeRestriction = ageRestriction,
        };

        return new KomgaAuthResult
        {
            JellyfinUser = user,
            KomgaUser = komgaUser,
            IsAdmin = isAdmin,
            CanDownload = canDownload,
            AllowedLibraryIds = allowedLibraryIds,
            AllLibrariesAllowed = allAllowed,
            Token = token,
        };
    }

    private static bool HasPermission(User user, PermissionKind kind)
    {
        return user.Permissions.Any(p => p.Kind == kind && p.Value);
    }

    private static List<string> GetPreferenceList(User user, PreferenceKind kind)
    {
        var pref = user.Preferences.FirstOrDefault(p => p.Kind == kind);
        if (pref is null || string.IsNullOrWhiteSpace(pref.Value))
        {
            return new List<string>();
        }

        return pref.Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }
}
