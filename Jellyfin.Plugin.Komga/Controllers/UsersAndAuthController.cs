using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Models;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class UsersAndAuthController : KomgaControllerBase
{
    public UsersAndAuthController(KomgaAuthService authService) : base(authService)
    {
    }

    [HttpGet("komga/api/v2/users/me")]
    public async Task<IActionResult> GetCurrentUser()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;
        return Ok(auth!.KomgaUser);
    }

    [HttpGet("komga/api/v2/users")]
    public async Task<IActionResult> GetUsers()
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;
        return Ok(new[] { auth!.KomgaUser });
    }

    [HttpGet("komga/api/v2/users/me/authentication-activity")]
    [HttpGet("komga/api/v2/users/authentication-activity")]
    public async Task<IActionResult> GetAuthActivity()
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;
        return Ok(PageDto<object>.FromList(Array.Empty<object>(), 0, 20));
    }

    [HttpGet("komga/api/v2/users/me/api-keys")]
    public async Task<IActionResult> GetApiKeys()
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;
        return Ok(Array.Empty<object>());
    }

    [HttpGet("komga/api/v1/claim")]
    public IActionResult GetClaimStatus()
    {
        return Ok(new ClaimStatusDto { IsClaimed = true });
    }

    [HttpGet("komga/api/v1/login/set-cookie")]
    public async Task<IActionResult> SetCookie()
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;
        return NoContent();
    }

    [HttpPost("komga/api/logout")]
    [HttpGet("komga/api/logout")]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(KomgaAuthService.TokenCookieName, new Microsoft.AspNetCore.Http.CookieOptions
        {
            Path = "/komga",
        });
        return NoContent();
    }
}
