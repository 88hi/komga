using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Komga.Models;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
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

public class KomgaAuthService
{
    public const string TokenCookieName = "KOMGA_JF_TOKEN";

    private readonly IAuthorizationContext _authorizationContext;
    private readonly ISessionManager _sessionManager;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<KomgaAuthService> _logger;

    public KomgaAuthService(
        IAuthorizationContext authorizationContext,
        ISessionManager sessionManager,
        IUserManager userManager,
        ILibraryManager libraryManager,
        ILogger<KomgaAuthService> logger)
    {
        _authorizationContext = authorizationContext;
        _sessionManager = sessionManager;
        _userManager = userManager;
        _libraryManager = libraryManager;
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
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "AuthorizationContext lookup failed");
        }

        // Fallback to cookie token (needed for <img>, download links, and SSE EventSource)
        if (user is null && httpContext.Request.Cookies.TryGetValue(TokenCookieName, out var cookieToken) && !string.IsNullOrWhiteSpace(cookieToken))
        {
            try
            {
                var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
                var session = await _sessionManager
                    .GetSessionByAuthenticationToken(cookieToken, string.Empty, remoteIp)
                    .ConfigureAwait(false);
                if (session is not null)
                {
                    user = _userManager.GetUserById(session.UserId);
                    token = cookieToken;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Session lookup via cookie failed");
            }
        }

        // Also check X-Emby-Token directly if AuthorizationContext didn't populate user
        if (user is null && httpContext.Request.Headers.TryGetValue("X-Emby-Token", out var headerToken) && !string.IsNullOrWhiteSpace(headerToken))
        {
            try
            {
                var rawToken = headerToken.ToString();
                var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
                var session = await _sessionManager
                    .GetSessionByAuthenticationToken(rawToken, string.Empty, remoteIp)
                    .ConfigureAwait(false);
                if (session is not null)
                {
                    user = _userManager.GetUserById(session.UserId);
                    token = rawToken;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Session lookup via X-Emby-Token failed");
            }
        }

        if (user is null)
        {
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

    private KomgaAuthResult BuildAuthResult(User user, string? token)
    {
        var isAdmin = HasPermission(user, PermissionKind.IsAdministrator);
        var enableAllFolders = isAdmin || HasPermission(user, PermissionKind.EnableAllFolders);
        var canDownload = isAdmin || HasPermission(user, PermissionKind.EnableContentDownloading);

        var enabledFolders = GetPreferenceList(user, PreferenceKind.EnabledFolders);
        var blockedFolders = GetPreferenceList(user, PreferenceKind.BlockedMediaFolders);
        var allowedTags = GetPreferenceList(user, PreferenceKind.AllowedTags);
        var blockedTags = GetPreferenceList(user, PreferenceKind.BlockedTags);

        var booksLibraries = _libraryManager.GetVirtualFolders()
            .Where(vf => vf.CollectionType == CollectionTypeOptions.books)
            .ToList();

        var allowedLibraryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var vf in booksLibraries)
        {
            if (string.IsNullOrWhiteSpace(vf.ItemId))
            {
                continue;
            }

            if (blockedFolders.Contains(vf.ItemId, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (enableAllFolders || enabledFolders.Contains(vf.ItemId, StringComparer.OrdinalIgnoreCase))
            {
                allowedLibraryIds.Add(vf.ItemId);
            }
        }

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
            SharedAllLibraries = enableAllFolders && blockedFolders.Count == 0,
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
            AllLibrariesAllowed = enableAllFolders && blockedFolders.Count == 0,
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
