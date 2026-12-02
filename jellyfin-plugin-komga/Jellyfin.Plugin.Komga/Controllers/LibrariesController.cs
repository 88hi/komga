using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Scanner;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class LibrariesController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaQueryService _query;
    private readonly KomgaLibrarySyncService _syncService;

    public LibrariesController(
        KomgaAuthService authService,
        KomgaDb db,
        KomgaQueryService query,
        KomgaLibrarySyncService syncService) : base(authService)
    {
        _db = db;
        _query = query;
        _syncService = syncService;
    }

    [HttpGet("komga/api/v1/libraries")]
    public async Task<IActionResult> GetLibraries()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;
        return Ok(_query.GetVisibleLibraries(auth!));
    }

    [HttpGet("komga/api/v1/libraries/{libraryId}")]
    public async Task<IActionResult> GetLibraryById(string libraryId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        if (!_query.IsLibraryAllowed(auth!, libraryId)) return NotFound();
        var lib = _db.GetLibraryById(libraryId);
        return lib is null ? NotFound() : Ok(lib.Value.Dto);
    }

    [HttpPost("komga/api/v1/libraries/{libraryId}/scan")]
    public async Task<IActionResult> ScanLibrary(string libraryId, [FromQuery] bool deep = false)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_query.IsLibraryAllowed(auth!, libraryId)) return NotFound();
        _syncService.QueueScanLibrary(libraryId, forceAnalyze: deep);
        return Accepted();
    }

    [HttpPost("komga/api/v1/libraries/{libraryId}/analyze")]
    public async Task<IActionResult> AnalyzeLibrary(string libraryId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_query.IsLibraryAllowed(auth!, libraryId)) return NotFound();
        _syncService.QueueScanLibrary(libraryId, forceAnalyze: true);
        return Accepted();
    }

    [HttpPost("komga/api/v1/libraries/{libraryId}/metadata/refresh")]
    public async Task<IActionResult> RefreshLibraryMetadata(string libraryId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_query.IsLibraryAllowed(auth!, libraryId)) return NotFound();
        _syncService.QueueScanLibrary(libraryId, forceAnalyze: true);
        return Accepted();
    }

    [HttpPost("komga/api/v1/libraries/{libraryId}/empty-trash")]
    public async Task<IActionResult> EmptyTrash(string libraryId)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;
        return Accepted();
    }
}
