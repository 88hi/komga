using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class CollectionsController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaQueryService _query;
    private readonly KomgaSseService _sse;

    public CollectionsController(
        KomgaAuthService authService,
        KomgaDb db,
        KomgaQueryService query,
        KomgaSseService sse) : base(authService)
    {
        _db = db;
        _query = query;
        _sse = sse;
    }

    [HttpGet("komga/api/v1/collections")]
    public async Task<IActionResult> GetCollections()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var search = Request.Query["search"].FirstOrDefault();
        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var (page, size, unpaged) = ExtractPaging(Request.Query);

        var visibleSeries = _query.GetAllVisibleSeries(auth!)
            .Where(s => libraryIds.Count == 0 || libraryIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Select(s => s.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var cols = _db.GetCollections()
            .Where(c => string.IsNullOrWhiteSpace(search) || c.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(c =>
            {
                var filteredIds = c.SeriesIds.Where(id => visibleSeries.Contains(id)).ToList();
                return new CollectionDto
                {
                    Id = c.Id,
                    Name = c.Name,
                    Ordered = c.Ordered,
                    CreatedDate = c.CreatedDate,
                    LastModifiedDate = c.LastModifiedDate,
                    SeriesIds = filteredIds,
                    Filtered = filteredIds.Count != c.SeriesIds.Count,
                    LibraryId = c.LibraryId,
                };
            })
            .Where(c =>
                libraryIds.Count == 0 ||
                (!string.IsNullOrEmpty(c.LibraryId)
                    ? libraryIds.Contains(c.LibraryId, StringComparer.OrdinalIgnoreCase)
                    : c.SeriesIds.Count > 0))
            .ToList();

        return Ok(PageDto<CollectionDto>.FromList(cols, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/collections/{id}")]
    public async Task<IActionResult> GetCollectionById(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var col = _db.GetCollectionById(id);
        if (col is null) return NotFound();

        var visibleSeries = _query.GetAllVisibleSeries(auth!).Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var filteredIds = col.SeriesIds.Where(sid => visibleSeries.Contains(sid)).ToList();

        return Ok(new CollectionDto
        {
            Id = col.Id,
            Name = col.Name,
            Ordered = col.Ordered,
            CreatedDate = col.CreatedDate,
            LastModifiedDate = col.LastModifiedDate,
            SeriesIds = filteredIds,
            Filtered = filteredIds.Count != col.SeriesIds.Count,
            LibraryId = col.LibraryId,
        });
    }

    [HttpPost("komga/api/v1/collections")]
    public async Task<IActionResult> CreateCollection([FromBody] CollectionCreationDto dto)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var created = _db.CreateCollection(dto);
        _sse.Publish("CollectionAdded", new { collectionId = created.Id, seriesIds = created.SeriesIds });
        return Ok(created);
    }

    [HttpPatch("komga/api/v1/collections/{id}")]
    public async Task<IActionResult> UpdateCollection(string id, [FromBody] CollectionUpdateDto dto)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var updated = _db.UpdateCollection(id, dto);
        if (updated is null) return NotFound();

        _sse.Publish("CollectionChanged", new { collectionId = updated.Id, seriesIds = updated.SeriesIds });
        return NoContent();
    }

    [HttpDelete("komga/api/v1/collections/{id}")]
    public async Task<IActionResult> DeleteCollection(string id)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var existing = _db.GetCollectionById(id);
        if (existing is null) return NotFound();

        _db.DeleteCollection(id);
        _sse.Publish("CollectionDeleted", new { collectionId = id, seriesIds = existing.SeriesIds });
        return NoContent();
    }

    [HttpGet("komga/api/v1/collections/{id}/series")]
    public async Task<IActionResult> GetCollectionSeries(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var col = _db.GetCollectionById(id);
        if (col is null) return NotFound();

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var readStatusFilter = ExtractQueryStringList(Request.Query, "read_status");
        var seriesById = _query.GetAllVisibleSeries(auth!).ToDictionary(s => s.Id, s => s);

        var items = col.SeriesIds
            .Select(sid => seriesById.TryGetValue(sid, out var s) ? s : null)
            .Where(s => s is not null)
            .Select(s => s!)
            .Where(s => libraryIds.Count == 0 || libraryIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Where(s =>
            {
                if (readStatusFilter.Count == 0) return true;
                var status = s.BooksReadCount == s.BooksCount && s.BooksCount > 0 ? "READ"
                    : (s.BooksInProgressCount > 0 || (s.BooksReadCount > 0 && s.BooksUnreadCount > 0)) ? "IN_PROGRESS"
                    : "UNREAD";
                return readStatusFilter.Contains(status, StringComparer.OrdinalIgnoreCase);
            })
            .ToList();

        if (!col.Ordered)
        {
            items = items.OrderBy(s => s.Metadata.TitleSort, NaturalSortComparer.Instance).ToList();
        }

        return Ok(PageDto<SeriesDto>.FromList(items, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/collections/{id}/thumbnail")]
    public async Task<IActionResult> GetCollectionThumbnail(string id)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var col = _db.GetCollectionById(id);
        if (col is null) return NotFound();

        var selected = _db.GetSelectedThumbnail("COLLECTION", id);
        if (selected is not null && System.IO.File.Exists(selected.FilePath))
            return PhysicalFile(selected.FilePath, selected.MediaType);

        foreach (var sid in col.SeriesIds)
        {
            if (_query.GetSeriesById(auth!, sid) is null) continue;
            var st = _db.GetSelectedThumbnail("SERIES", sid);
            if (st is not null && System.IO.File.Exists(st.FilePath))
                return PhysicalFile(st.FilePath, st.MediaType);

            var firstBook = _db.GetBooksBySeries(sid).OrderBy(b => b.Metadata.NumberSort).FirstOrDefault();
            if (firstBook is not null)
            {
                var bt = _db.GetSelectedThumbnail("BOOK", firstBook.Id);
                if (bt is not null && System.IO.File.Exists(bt.FilePath))
                    return PhysicalFile(bt.FilePath, bt.MediaType);
            }
        }

        return NotFound();
    }

    [HttpGet("komga/api/v1/collections/{id}/thumbnails")]
    public async Task<IActionResult> GetCollectionThumbnails(string id)
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var list = _db.GetThumbnails("COLLECTION", id)
            .Select(t => new ThumbnailSeriesCollectionDto
            {
                Id = t.Id,
                CollectionId = id,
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

    [HttpGet("komga/api/v1/collections/{id}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> GetCollectionThumbnailById(string id, string thumbnailId)
    {
        var (_, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var thumb = _db.GetThumbnailById(thumbnailId);
        if (thumb is null || thumb.OwnerType != "COLLECTION" || thumb.OwnerId != id || !System.IO.File.Exists(thumb.FilePath))
            return NotFound();

        return PhysicalFile(thumb.FilePath, thumb.MediaType);
    }

    [HttpPost("komga/api/v1/collections/{id}/thumbnails")]
    public async Task<IActionResult> UploadCollectionThumbnail(string id, [FromForm] IFormFile file, [FromQuery] bool selected = true)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (_db.GetCollectionById(id) is null) return NotFound();

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms).ConfigureAwait(false);
        var thumbData = ArchiveReader.GenerateThumbnail(ms.ToArray(), Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600);
        if (thumbData is null) return BadRequest(new { message = "Invalid image" });

        var saved = _db.SaveThumbnail("COLLECTION", id, "USER_UPLOADED", selected, "image/jpeg", thumbData.Value.Width, thumbData.Value.Height, thumbData.Value.JpegBytes);
        _sse.Publish("ThumbnailSeriesCollectionAdded", new { collectionId = id, selected = saved.Selected });

        return Ok(new ThumbnailSeriesCollectionDto
        {
            Id = saved.Id,
            CollectionId = id,
            Type = saved.Type,
            Selected = saved.Selected,
            MediaType = saved.MediaType,
            FileSize = saved.FileSize,
            Width = saved.Width,
            Height = saved.Height,
        });
    }

    [HttpPut("komga/api/v1/collections/{id}/thumbnails/{thumbnailId}/selected")]
    public async Task<IActionResult> SelectCollectionThumbnail(string id, string thumbnailId)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_db.SelectThumbnail("COLLECTION", id, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailSeriesCollectionAdded", new { collectionId = id, selected = true });
        return Accepted();
    }

    [HttpDelete("komga/api/v1/collections/{id}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> DeleteCollectionThumbnail(string id, string thumbnailId)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        if (!_db.DeleteThumbnail("COLLECTION", id, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailSeriesCollectionDeleted", new { collectionId = id, selected = false });
        return Accepted();
    }
}
