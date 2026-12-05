using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class ReadListsController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaQueryService _query;
    private readonly KomgaSseService _sse;

    public ReadListsController(
        KomgaAuthService authService,
        KomgaDb db,
        KomgaQueryService query,
        KomgaSseService sse) : base(authService)
    {
        _db = db;
        _query = query;
        _sse = sse;
    }

    [HttpGet("komga/api/v1/readlists")]
    public async Task<IActionResult> GetReadLists()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var search = Request.Query["search"].FirstOrDefault();
        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var (page, size, unpaged) = ExtractPaging(Request.Query);

        var visibleBooks = _query.GetAllVisibleBooks(auth!)
            .Where(b => libraryIds.Count == 0 || libraryIds.Contains(b.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Select(b => b.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var lists = _db.GetReadLists()
            .Where(r => string.IsNullOrWhiteSpace(search) || r.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(r =>
            {
                var filteredIds = r.BookIds.Where(id => visibleBooks.Contains(id)).ToList();
                return new ReadListDto
                {
                    Id = r.Id,
                    Name = r.Name,
                    Summary = r.Summary,
                    Ordered = r.Ordered,
                    CreatedDate = r.CreatedDate,
                    LastModifiedDate = r.LastModifiedDate,
                    BookIds = filteredIds,
                    Filtered = filteredIds.Count != r.BookIds.Count,
                    LibraryId = r.LibraryId,
                };
            })
            .Where(r =>
                libraryIds.Count == 0 ||
                (!string.IsNullOrEmpty(r.LibraryId)
                    ? libraryIds.Contains(r.LibraryId, StringComparer.OrdinalIgnoreCase)
                    : r.BookIds.Count > 0))
            .ToList();

        return Ok(PageDto<ReadListDto>.FromList(lists, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/readlists/{id}")]
    public async Task<IActionResult> GetReadListById(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var visibleBooks = _query.GetAllVisibleBooks(auth!).Select(b => b.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var filteredIds = rl.BookIds.Where(bid => visibleBooks.Contains(bid)).ToList();

        return Ok(new ReadListDto
        {
            Id = rl.Id,
            Name = rl.Name,
            Summary = rl.Summary,
            Ordered = rl.Ordered,
            CreatedDate = rl.CreatedDate,
            LastModifiedDate = rl.LastModifiedDate,
            BookIds = filteredIds,
            Filtered = filteredIds.Count != rl.BookIds.Count,
            LibraryId = rl.LibraryId,
        });
    }

    [HttpPost("komga/api/v1/readlists")]
    public async Task<IActionResult> CreateReadList([FromBody] ReadListCreationDto dto)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var created = _db.CreateReadList(dto);
        _sse.Publish("ReadListAdded", new { readListId = created.Id, bookIds = created.BookIds });
        return Ok(created);
    }

    [HttpPatch("komga/api/v1/readlists/{id}")]
    public async Task<IActionResult> UpdateReadList(string id, [FromBody] ReadListUpdateDto dto)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var updated = _db.UpdateReadList(id, dto);
        if (updated is null) return NotFound();

        _sse.Publish("ReadListChanged", new { readListId = updated.Id, bookIds = updated.BookIds });
        return NoContent();
    }

    [HttpDelete("komga/api/v1/readlists/{id}")]
    public async Task<IActionResult> DeleteReadList(string id)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var existing = _db.GetReadListById(id);
        if (existing is null) return NotFound();

        _db.DeleteReadList(id);
        _sse.Publish("ReadListDeleted", new { readListId = id, bookIds = existing.BookIds });
        return NoContent();
    }

    [HttpGet("komga/api/v1/readlists/{id}/books")]
    public async Task<IActionResult> GetReadListBooks(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var readStatusFilter = ExtractQueryStringList(Request.Query, "read_status");
        var mediaStatuses = ExtractQueryStringList(Request.Query, "media_status");
        var deletedFilter = Request.Query.TryGetValue("deleted", out var delRaw) && bool.TryParse(delRaw.FirstOrDefault(), out var delVal)
            ? (bool?)delVal
            : null;
        var booksById = _query.GetAllVisibleBooks(auth!).ToDictionary(b => b.Id, b => b);

        var items = rl.BookIds
            .Select(bid => booksById.TryGetValue(bid, out var b) ? b : null)
            .Where(b => b is not null)
            .Select(b => b!)
            .Where(b => deletedFilter is null || b.Deleted == deletedFilter.Value)
            .Where(b => mediaStatuses.Count == 0 || mediaStatuses.Contains(b.Media.Status, StringComparer.OrdinalIgnoreCase))
            .Where(b => libraryIds.Count == 0 || libraryIds.Contains(b.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Where(b =>
            {
                if (readStatusFilter.Count == 0) return true;
                var status = b.ReadProgress is null ? "UNREAD"
                    : b.ReadProgress.Completed ? "READ"
                    : "IN_PROGRESS";
                return readStatusFilter.Contains(status, StringComparer.OrdinalIgnoreCase);
            })
            .ToList();

        return Ok(PageDto<BookDto>.FromList(items, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/readlists/{id}/read-progress/tachiyomi")]
    public async Task<IActionResult> GetReadListTachiyomiReadProgress(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var booksById = _query.GetAllVisibleBooks(auth!).ToDictionary(b => b.Id, b => b);
        var books = rl.BookIds
            .Select(bid => booksById.TryGetValue(bid, out var b) ? b : null)
            .Where(b => b is not null && !b.Deleted)
            .Select(b => b!)
            .ToList();

        var readCount = 0;
        var inProgressCount = 0;
        var unreadCount = 0;
        var lastContinuous = 0;
        var continuous = true;

        foreach (var b in books)
        {
            if (b.ReadProgress?.Completed == true)
            {
                readCount++;
                if (continuous) lastContinuous++;
            }
            else
            {
                continuous = false;
                if (b.ReadProgress is not null) inProgressCount++;
                else unreadCount++;
            }
        }

        return Ok(new
        {
            booksCount = books.Count,
            booksReadCount = readCount,
            booksUnreadCount = unreadCount,
            booksInProgressCount = inProgressCount,
            lastReadContinuousIndex = lastContinuous,
        });
    }

    [HttpPut("komga/api/v1/readlists/{id}/read-progress/tachiyomi")]
    public async Task<IActionResult> UpdateReadListTachiyomiReadProgress(string id, [FromBody] TachiyomiReadProgressUpdateDto body)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var target = Math.Max(0, body.LastBookRead);
        for (var i = 0; i < rl.BookIds.Count; i++)
        {
            var br = _db.GetBookRow(rl.BookIds[i]);
            if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) continue;

            if (i < target)
            {
                _db.UpsertReadProgress(br.Id, auth!.KomgaUser.Id, Math.Max(1, br.Media.PagesCount), completed: true);
                _query.SyncReadProgressToJellyfin(auth, br.Url, completed: true);
            }
            else
            {
                _db.DeleteReadProgress(br.Id, auth!.KomgaUser.Id);
                _query.SyncReadProgressToJellyfin(auth, br.Url, completed: false);
            }
        }

        return NoContent();
    }

    [HttpGet("komga/api/v1/readlists/{id}/books/{bookId}/previous")]
    public async Task<IActionResult> GetPreviousBookInReadList(string id, string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var idx = rl.BookIds.FindIndex(bid => string.Equals(bid, bookId, StringComparison.OrdinalIgnoreCase));
        if (idx <= 0) return NotFound();

        var prev = _query.GetBookById(auth!, rl.BookIds[idx - 1]);
        return prev is null ? NotFound() : Ok(prev);
    }

    [HttpGet("komga/api/v1/readlists/{id}/books/{bookId}/next")]
    public async Task<IActionResult> GetNextBookInReadList(string id, string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var idx = rl.BookIds.FindIndex(bid => string.Equals(bid, bookId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0 || idx >= rl.BookIds.Count - 1) return NotFound();

        var next = _query.GetBookById(auth!, rl.BookIds[idx + 1]);
        return next is null ? NotFound() : Ok(next);
    }

    [HttpGet("komga/api/v1/readlists/{id}/thumbnail")]
    public async Task<IActionResult> GetReadListThumbnail(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var rl = _db.GetReadListById(id);
        if (rl is null) return NotFound();

        var selected = _db.GetSelectedThumbnail("READLIST", id);
        if (selected is not null && System.IO.File.Exists(selected.FilePath))
            return PhysicalFile(selected.FilePath, selected.MediaType);

        foreach (var bid in rl.BookIds)
        {
            if (_query.GetBookById(auth!, bid) is null) continue;
            var bt = _db.GetSelectedThumbnail("BOOK", bid);
            if (bt is not null && System.IO.File.Exists(bt.FilePath))
                return PhysicalFile(bt.FilePath, bt.MediaType);
        }

        return NotFound();
    }

    [HttpGet("komga/api/v1/readlists/{id}/thumbnails")]
    public async Task<IActionResult> GetReadListThumbnails(string id)
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var list = _db.GetThumbnails("READLIST", id)
            .Select(t => new ThumbnailReadListDto
            {
                Id = t.Id,
                ReadListId = id,
                Type = t.Type,
                Selected = t.Selected,
                MediaType = t.MediaType,
                FileSize = t.FileSize,
                Width = t.Width,
                Height = t.Height,
            })
            .ToList();
        return Ok(list);
    }

    [HttpGet("komga/api/v1/readlists/{id}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> GetReadListThumbnailById(string id, string thumbnailId)
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var thumb = _db.GetThumbnailById(thumbnailId);
        if (thumb is null || thumb.OwnerType != "READLIST" || thumb.OwnerId != id || !System.IO.File.Exists(thumb.FilePath))
            return NotFound();

        return PhysicalFile(thumb.FilePath, thumb.MediaType);
    }

    [HttpPost("komga/api/v1/readlists/{id}/thumbnails")]
    public async Task<IActionResult> UploadReadListThumbnail(string id, [FromForm] IFormFile file, [FromQuery] bool selected = true)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (_db.GetReadListById(id) is null) return NotFound();

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms).ConfigureAwait(false);
        var thumbData = ArchiveReader.GenerateThumbnail(ms.ToArray(), Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600);
        if (thumbData is null) return BadRequest(new { message = "Invalid image" });

        var saved = _db.SaveThumbnail("READLIST", id, "USER_UPLOADED", selected, "image/jpeg", thumbData.Value.Width, thumbData.Value.Height, thumbData.Value.JpegBytes);
        _sse.Publish("ThumbnailReadListAdded", new { readListId = id, selected = saved.Selected });

        return Ok(new ThumbnailReadListDto
        {
            Id = saved.Id,
            ReadListId = id,
            Type = saved.Type,
            Selected = saved.Selected,
            MediaType = saved.MediaType,
            FileSize = saved.FileSize,
            Width = saved.Width,
            Height = saved.Height,
        });
    }

    [HttpPut("komga/api/v1/readlists/{id}/thumbnails/{thumbnailId}/selected")]
    public async Task<IActionResult> SelectReadListThumbnail(string id, string thumbnailId)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_db.SelectThumbnail("READLIST", id, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailReadListAdded", new { readListId = id, selected = true });
        return Accepted();
    }

    [HttpDelete("komga/api/v1/readlists/{id}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> DeleteReadListThumbnail(string id, string thumbnailId)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_db.DeleteThumbnail("READLIST", id, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailReadListDeleted", new { readListId = id, selected = false });
        return Accepted();
    }
}
