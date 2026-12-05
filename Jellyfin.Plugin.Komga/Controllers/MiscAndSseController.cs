using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class MiscAndSseController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaSseService _sse;
    private readonly KomgaLibrarySyncService _syncService;

    public MiscAndSseController(
        KomgaAuthService authService,
        KomgaDb db,
        KomgaSseService sse,
        KomgaLibrarySyncService syncService) : base(authService)
    {
        _db = db;
        _sse = sse;
        _syncService = syncService;
    }

    [HttpGet("komga/api/v1/client-settings/global/list")]
    public IActionResult GetGlobalClientSettings()
    {
        return Ok(_db.GetClientSettings("GLOBAL"));
    }

    [HttpPatch("komga/api/v1/client-settings/global")]
    public async Task<IActionResult> SaveGlobalClientSettings([FromBody] Dictionary<string, ClientSettingGlobalUpdateDto> body)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var entries = body.ToDictionary(kv => kv.Key, kv => (kv.Value.Value, kv.Value.AllowUnauthorized));
        _db.SaveClientSettings("GLOBAL", entries);
        return NoContent();
    }

    [HttpGet("komga/api/v1/client-settings/user/list")]
    public async Task<IActionResult> GetUserClientSettings()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        return Ok(_db.GetClientSettings($"USER:{auth!.KomgaUser.Id}"));
    }

    [HttpPatch("komga/api/v1/client-settings/user")]
    public async Task<IActionResult> SaveUserClientSettings([FromBody] Dictionary<string, ClientSettingUserUpdateDto> body)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var entries = body.ToDictionary(kv => kv.Key, kv => (kv.Value.Value, false));
        _db.SaveClientSettings($"USER:{auth!.KomgaUser.Id}", entries);
        return NoContent();
    }

    [HttpGet("komga/api/v1/oauth2/providers")]
    public IActionResult GetOAuth2Providers() => Ok(Array.Empty<object>());

    [HttpGet("komga/api/v1/announcements")]
    public IActionResult GetAnnouncements() => Ok(new
    {
        version = "https://jsonfeed.org/version/1.1",
        title = "Komga",
        items = Array.Empty<object>(),
    });

    [HttpGet("komga/api/v1/releases")]
    public IActionResult GetReleases() => Ok(Array.Empty<object>());

    [HttpGet("komga/api/v1/settings")]
    public IActionResult GetServerSettings() => Ok(new
    {
        deleteEmptyCollections = false,
        deleteEmptyReadLists = false,
        nextUiAsDefault = true,
    });

    [HttpGet("komga/actuator/info")]
    public IActionResult GetActuatorInfo() => Ok(new
    {
        build = new { version = "1.0.0-jellyfin" },
        git = new { branch = "jellyfin-plugin", commit = new { id = "native" } },
    });

    [HttpGet("komga/api/plugin/status")]
    public async Task<IActionResult> GetPluginStatus()
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var counts = _db.GetCounts();
        return Ok(new
        {
            librariesCount = counts.Libraries,
            seriesCount = counts.Series,
            booksCount = counts.Books,
            scanning = _syncService.IsScanning,
        });
    }

    [HttpPost("komga/api/plugin/scan-all")]
    public async Task<IActionResult> TriggerScanAll()
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        _syncService.QueueScanAll(forceAnalyze: false);
        return Accepted();
    }

    [HttpGet("komga/sse/v1/events")]
    public async Task StreamEvents(CancellationToken cancellationToken)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null)
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Append("X-Accel-Buffering", "no");

        var (clientId, reader) = _sse.Subscribe();
        try
        {
            // Send initial task queue status
            var initialCount = _syncService.IsScanning ? 1 : 0;
            var initJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                count = initialCount,
                countByType = initialCount > 0
                    ? new Dictionary<string, int> { ["SCAN_LIBRARY"] = 1 }
                    : new Dictionary<string, int>(),
            });
            await Response.WriteAsync($"event: TaskQueueStatus\ndata: {initJson}\n\n", cancellationToken).ConfigureAwait(false);
            await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);

            await foreach (var evt in reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await Response.WriteAsync($"event: {evt.EventName}\ndata: {evt.JsonData}\n\n", cancellationToken).ConfigureAwait(false);
                await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _sse.Unsubscribe(clientId);
        }
    }
}
