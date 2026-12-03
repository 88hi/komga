using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class LibrariesController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaQueryService _query;
    private readonly KomgaLibrarySyncService _syncService;
    private readonly KomgaSseService _sse;

    public LibrariesController(
        KomgaAuthService authService,
        KomgaDb db,
        KomgaQueryService query,
        KomgaLibrarySyncService syncService,
        KomgaSseService sse) : base(authService)
    {
        _db = db;
        _query = query;
        _syncService = syncService;
        _sse = sse;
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

    [HttpPost("komga/api/v1/libraries")]
    public async Task<IActionResult> AddLibrary([FromBody] LibraryCreationDto dto)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            return BadRequest(new { message = "栏目/库名称不能为空" });
        }

        var roots = KomgaDb.NormalizeRoots(dto.Root, dto.Roots);
        if (roots.Count == 0)
        {
            return BadRequest(new { message = "请至少选择一个书籍文件夹" });
        }

        var created = _db.CreateLibrary(
            dto.Name,
            roots,
            dto.ScanDepth ?? 1,
            posterMode: dto.PosterMode,
            readingMode: dto.ReadingMode);
        _sse.Publish("LibraryAdded", new { libraryId = created.Id });
        _syncService.QueueScanLibrary(created.Id, forceAnalyze: false);
        return Ok(created);
    }

    [HttpPut("komga/api/v1/libraries/{libraryId}")]
    [HttpPatch("komga/api/v1/libraries/{libraryId}")]
    public async Task<IActionResult> UpdateLibrary(string libraryId, [FromBody] LibraryUpdateDto dto)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var existing = _db.GetLibraryById(libraryId);
        if (existing is null || !_query.IsLibraryAllowed(auth!, libraryId)) return NotFound();

        List<string>? newRoots = null;
        if (dto.Root is not null || dto.Roots is not null)
        {
            newRoots = KomgaDb.NormalizeRoots(dto.Root, dto.Roots);
            if (newRoots.Count == 0)
            {
                return BadRequest(new { message = "请至少选择一个书籍文件夹" });
            }
        }

        var updated = _db.UpdateLibrary(
            libraryId,
            dto.Name,
            newRoots,
            dto.ScanDepth,
            dto.PosterMode,
            dto.ReadingMode);
        if (updated is null) return NotFound();

        var posterModeChanged = dto.PosterMode is not null
            && !string.Equals(updated.PosterMode, existing.Value.Dto.PosterMode, StringComparison.OrdinalIgnoreCase);

        if (posterModeChanged)
        {
            _db.ClearGeneratedBookThumbnailsForLibrary(libraryId);
        }

        _sse.Publish("LibraryChanged", new { libraryId });
        if (newRoots is not null
            || (dto.ScanDepth.HasValue && dto.ScanDepth.Value != existing.Value.Dto.ScanDepth)
            || posterModeChanged)
        {
            _syncService.QueueScanLibrary(libraryId, forceAnalyze: false);
        }
        return NoContent();
    }

    [HttpDelete("komga/api/v1/libraries/{libraryId}")]
    public async Task<IActionResult> DeleteLibrary(string libraryId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_query.IsLibraryAllowed(auth!, libraryId)) return NotFound();
        if (!_db.DeleteLibrary(libraryId)) return NotFound();

        _sse.Publish("LibraryDeleted", new { libraryId });
        return NoContent();
    }

    [HttpPost("komga/api/plugin/libraries/reorder")]
    public async Task<IActionResult> ReorderLibraries([FromBody] LibraryReorderDto dto)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        _db.ReorderLibraries(dto.LibraryIds ?? new List<string>());
        _sse.Publish("LibraryChanged", new { libraryId = "all" });
        return NoContent();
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
