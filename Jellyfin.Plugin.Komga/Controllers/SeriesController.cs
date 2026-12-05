using System.Text.Json;
using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class SeriesController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaQueryService _query;
    private readonly KomgaLibrarySyncService _syncService;
    private readonly KomgaSseService _sse;

    public SeriesController(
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

    [HttpPost("komga/api/v1/series/list")]
    public async Task<IActionResult> GetSeriesList([FromBody] SearchRequestDto? search)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var sort = ExtractSort(Request.Query);
        var items = _query.SearchSeries(auth!, search, sort);
        return Ok(PageDto<SeriesDto>.FromList(items, page, size, unpaged));
    }

    [HttpPost("komga/api/v1/series/list/alphabetical-groups")]
    public async Task<IActionResult> GetAlphabeticalGroups([FromBody] SearchRequestDto? search)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var items = _query.SearchSeries(auth!, search, new[] { "metadata.titleSort,asc" });
        var groups = items
            .GroupBy(s =>
            {
                var ch = s.Metadata.TitleSort.TrimStart().FirstOrDefault();
                if (char.IsLetter(ch)) return char.ToUpperInvariant(ch).ToString();
                return "#";
            })
            .Select(g => new GroupCountDto { Group = g.Key, Count = g.Count() })
            .OrderBy(g => g.Group == "#" ? " " : g.Group, StringComparer.Ordinal)
            .ToList();
        return Ok(groups);
    }

    [HttpGet("komga/api/v1/series/new")]
    public async Task<IActionResult> GetNewSeries()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var oneshotFilter = Request.Query.TryGetValue("oneshot", out var os) && bool.TryParse(os.FirstOrDefault(), out var osVal) ? (bool?)osVal : null;
        var (page, size, unpaged) = ExtractPaging(Request.Query);

        var items = _query.GetAllVisibleSeries(auth!)
            .Where(s => !s.Deleted)
            .Where(s => libraryIds.Count == 0 || libraryIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Where(s => oneshotFilter is null || s.Oneshot == oneshotFilter.Value)
            .OrderByDescending(s => s.Created)
            .ToList();

        return Ok(PageDto<SeriesDto>.FromList(items, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/series/updated")]
    [HttpGet("komga/api/v1/series/latest")]
    public async Task<IActionResult> GetUpdatedSeries()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var oneshotFilter = Request.Query.TryGetValue("oneshot", out var os) && bool.TryParse(os.FirstOrDefault(), out var osVal) ? (bool?)osVal : null;
        var (page, size, unpaged) = ExtractPaging(Request.Query);

        var items = _query.GetAllVisibleSeries(auth!)
            .Where(s => !s.Deleted)
            .Where(s => libraryIds.Count == 0 || libraryIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Where(s => oneshotFilter is null || s.Oneshot == oneshotFilter.Value)
            .OrderByDescending(s => s.LastModified)
            .ToList();

        return Ok(PageDto<SeriesDto>.FromList(items, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/series/{seriesId}")]
    public async Task<IActionResult> GetSeriesById(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var series = _query.GetSeriesById(auth!, seriesId);
        return series is null ? NotFound() : Ok(series);
    }

    [HttpGet("komga/api/v1/series/{seriesId}/books")]
    public async Task<IActionResult> GetSeriesBooks(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var sort = ExtractSort(Request.Query);
        var mediaStatuses = ExtractQueryStringList(Request.Query, "media_status");
        var readStatuses = ExtractQueryStringList(Request.Query, "read_status");
        var deletedFilter = Request.Query.TryGetValue("deleted", out var delRaw) && bool.TryParse(delRaw.FirstOrDefault(), out var delVal)
            ? (bool?)delVal
            : null;

        var progressByBook = _db.GetReadProgressByUser(auth!.KomgaUser.Id);
        var items = _db.GetBooksBySeries(seriesId)
            .Select(b => KomgaQueryService.BuildBookDto(b, sr, progressByBook.TryGetValue(b.Id, out var rp) ? rp : null))
            .Where(b => deletedFilter is null || b.Deleted == deletedFilter.Value)
            .Where(b => mediaStatuses.Count == 0 || mediaStatuses.Contains(b.Media.Status, StringComparer.OrdinalIgnoreCase))
            .Where(b =>
            {
                if (readStatuses.Count == 0) return true;
                var status = b.ReadProgress is null ? "UNREAD"
                    : b.ReadProgress.Completed ? "READ"
                    : "IN_PROGRESS";
                return readStatuses.Contains(status, StringComparer.OrdinalIgnoreCase);
            })
            .ToList();

        var sorted = KomgaQueryService.SortBooks(items, sort.Count > 0 ? sort : new[] { "metadata.numberSort,asc" });
        return Ok(PageDto<BookDto>.FromList(sorted, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/series/{seriesId}/read-progress/tachiyomi")]
    [HttpGet("komga/api/v2/series/{seriesId}/read-progress/tachiyomi")]
    public async Task<IActionResult> GetSeriesTachiyomiReadProgress(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var books = _db.GetBooksBySeries(seriesId)
            .Where(b => !b.Deleted)
            .OrderBy(b => b.Metadata.NumberSort)
            .ThenBy(b => b.Number)
            .ToList();
        var progressByBook = _db.GetReadProgressByUser(auth!.KomgaUser.Id);

        var readCount = 0;
        var inProgressCount = 0;
        var unreadCount = 0;
        var lastContinuous = 0;
        var continuous = true;

        foreach (var b in books)
        {
            if (progressByBook.TryGetValue(b.Id, out var rp) && rp.Completed)
            {
                readCount++;
                if (continuous) lastContinuous++;
            }
            else
            {
                continuous = false;
                if (progressByBook.ContainsKey(b.Id)) inProgressCount++;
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

    [HttpPut("komga/api/v1/series/{seriesId}/read-progress/tachiyomi")]
    [HttpPut("komga/api/v2/series/{seriesId}/read-progress/tachiyomi")]
    public async Task<IActionResult> UpdateSeriesTachiyomiReadProgress(string seriesId, [FromBody] TachiyomiReadProgressUpdateDto body)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var books = _db.GetBooksBySeries(seriesId)
            .Where(b => !b.Deleted)
            .OrderBy(b => b.Metadata.NumberSort)
            .ThenBy(b => b.Number)
            .ToList();

        var target = Math.Max(0, body.LastBookRead);
        for (var i = 0; i < books.Count; i++)
        {
            var b = books[i];
            if (i < target)
            {
                _db.UpsertReadProgress(b.Id, auth!.KomgaUser.Id, Math.Max(1, b.Media.PagesCount), completed: true);
                _query.SyncReadProgressToJellyfin(auth, b.Url, completed: true);
            }
            else
            {
                _db.DeleteReadProgress(b.Id, auth!.KomgaUser.Id);
                _query.SyncReadProgressToJellyfin(auth, b.Url, completed: false);
            }
        }

        _sse.Publish("ReadProgressSeriesChanged", new { seriesId, userId = auth!.KomgaUser.Id });
        return NoContent();
    }

    [HttpGet("komga/api/v1/series/{seriesId}/collections")]
    public async Task<IActionResult> GetSeriesCollections(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var series = _query.GetSeriesById(auth!, seriesId);
        if (series is null) return NotFound();

        var cols = _db.GetCollections()
            .Where(c => c.SeriesIds.Contains(seriesId, StringComparer.OrdinalIgnoreCase))
            .ToList();
        return Ok(cols);
    }

    [HttpPatch("komga/api/v1/series/{seriesId}/metadata")]
    public async Task<IActionResult> UpdateSeriesMetadata(string seriesId, [FromBody] SeriesMetadataUpdateDto update)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var m = sr.Metadata;
        if (update.Status is not null) m.Status = update.Status;
        if (update.StatusLock.HasValue) m.StatusLock = update.StatusLock.Value;
        if (update.Title is not null) m.Title = update.Title;
        if (update.TitleLock.HasValue) m.TitleLock = update.TitleLock.Value;
        if (update.TitleSort is not null) m.TitleSort = update.TitleSort;
        if (update.TitleSortLock.HasValue) m.TitleSortLock = update.TitleSortLock.Value;
        if (update.Summary is not null) m.Summary = update.Summary;
        if (update.SummaryLock.HasValue) m.SummaryLock = update.SummaryLock.Value;
        if (update.ReadingDirection is not null) m.ReadingDirection = update.ReadingDirection;
        if (update.ReadingDirectionLock.HasValue) m.ReadingDirectionLock = update.ReadingDirectionLock.Value;
        if (update.Publisher is not null) m.Publisher = update.Publisher;
        if (update.PublisherLock.HasValue) m.PublisherLock = update.PublisherLock.Value;
        if (update.AgeRating.HasValue) m.AgeRating = update.AgeRating.Value;
        if (update.AgeRatingLock.HasValue) m.AgeRatingLock = update.AgeRatingLock.Value;
        if (update.Language is not null) m.Language = update.Language;
        if (update.LanguageLock.HasValue) m.LanguageLock = update.LanguageLock.Value;
        if (update.Genres is not null) m.Genres = update.Genres;
        if (update.GenresLock.HasValue) m.GenresLock = update.GenresLock.Value;
        if (update.Tags is not null) m.Tags = update.Tags;
        if (update.TagsLock.HasValue) m.TagsLock = update.TagsLock.Value;
        if (update.TotalBookCount.HasValue) m.TotalBookCount = update.TotalBookCount.Value;
        if (update.TotalBookCountLock.HasValue) m.TotalBookCountLock = update.TotalBookCountLock.Value;
        if (update.SharingLabels is not null) m.SharingLabels = update.SharingLabels;
        if (update.SharingLabelsLock.HasValue) m.SharingLabelsLock = update.SharingLabelsLock.Value;
        if (update.Links is not null) m.Links = update.Links;
        if (update.LinksLock.HasValue) m.LinksLock = update.LinksLock.Value;
        if (update.AlternateTitles is not null) m.AlternateTitles = update.AlternateTitles;
        if (update.AlternateTitlesLock.HasValue) m.AlternateTitlesLock = update.AlternateTitlesLock.Value;
        m.LastModified = DateTime.UtcNow;

        _db.UpsertSeries(new KomgaSeriesRow
        {
            Id = sr.Id,
            LibraryId = sr.LibraryId,
            Name = sr.Name,
            Url = sr.Url,
            Oneshot = sr.Oneshot,
            Deleted = sr.Deleted,
            Created = sr.Created,
            LastModified = DateTime.UtcNow,
            FileLastModified = sr.FileLastModified,
            Metadata = m,
        });

        _sse.Publish("SeriesChanged", new { seriesId = sr.Id, libraryId = sr.LibraryId });
        return NoContent();
    }

    [HttpPost("komga/api/v1/series/{seriesId}/read-progress")]
    public async Task<IActionResult> MarkSeriesRead(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var series = _query.GetSeriesById(auth!, seriesId);
        if (series is null) return NotFound();

        var books = _db.GetBooksBySeries(seriesId);
        foreach (var b in books)
        {
            var page = Math.Max(1, b.Media.PagesCount);
            _db.UpsertReadProgress(b.Id, auth!.KomgaUser.Id, page, completed: true);
            _query.SyncReadProgressToJellyfin(auth, b.Url, completed: true);
        }

        _sse.Publish("ReadProgressSeriesChanged", new { seriesId, userId = auth!.KomgaUser.Id });
        return NoContent();
    }

    [HttpDelete("komga/api/v1/series/{seriesId}/read-progress")]
    public async Task<IActionResult> MarkSeriesUnread(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var series = _query.GetSeriesById(auth!, seriesId);
        if (series is null) return NotFound();

        var books = _db.GetBooksBySeries(seriesId);
        foreach (var b in books)
        {
            _db.DeleteReadProgress(b.Id, auth!.KomgaUser.Id);
            _query.SyncReadProgressToJellyfin(auth, b.Url, completed: false);
        }

        _sse.Publish("ReadProgressSeriesDeleted", new { seriesId, userId = auth!.KomgaUser.Id });
        return NoContent();
    }

    [HttpPost("komga/api/v1/series/{seriesId}/analyze")]
    [HttpPost("komga/api/v1/series/{seriesId}/metadata/refresh")]
    public async Task<IActionResult> AnalyzeSeries(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        _syncService.QueueScanLibrary(sr.LibraryId, forceAnalyze: true);
        return Accepted();
    }

    [HttpGet("komga/api/v1/series/{seriesId}/thumbnail")]
    public async Task<IActionResult> GetSeriesThumbnail(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var selected = _db.GetSelectedThumbnail("SERIES", seriesId);
        if (selected is not null && System.IO.File.Exists(selected.FilePath))
        {
            Response.Headers.CacheControl = "private, max-age=86400";
            return PhysicalFile(selected.FilePath, selected.MediaType);
        }

        var firstBook = _db.GetBooksBySeries(seriesId)
            .OrderBy(b => b.Metadata.NumberSort)
            .ThenBy(b => b.Number)
            .FirstOrDefault();
        if (firstBook is null) return NotFound();

        var bookThumb = _db.GetSelectedThumbnail("BOOK", firstBook.Id);
        if (bookThumb is not null && System.IO.File.Exists(bookThumb.FilePath))
        {
            Response.Headers.CacheControl = "private, max-age=86400";
            return PhysicalFile(bookThumb.FilePath, bookThumb.MediaType);
        }

        if (System.IO.File.Exists(firstBook.Url))
        {
            var pageBytes = ArchiveReader.ReadFirstImageBytes(firstBook.Url);
            if (pageBytes is not null)
            {
                var gen = ArchiveReader.GenerateThumbnail(pageBytes, Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600);
                if (gen is not null)
                {
                    var saved = _db.SaveThumbnail("BOOK", firstBook.Id, "GENERATED", true, "image/jpeg", gen.Value.Width, gen.Value.Height, gen.Value.JpegBytes, $"gen_{firstBook.Id}");
                    Response.Headers.CacheControl = "private, max-age=86400";
                    return PhysicalFile(saved.FilePath, saved.MediaType);
                }
            }
        }

        return NotFound();
    }

    [HttpGet("komga/api/v1/series/{seriesId}/thumbnails")]
    public async Task<IActionResult> GetSeriesThumbnails(string seriesId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var list = _db.GetThumbnails("SERIES", seriesId)
            .Select(t => new ThumbnailSeriesDto
            {
                Id = t.Id,
                SeriesId = seriesId,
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

    [HttpGet("komga/api/v1/series/{seriesId}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> GetSeriesThumbnailById(string seriesId, string thumbnailId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        var thumb = _db.GetThumbnailById(thumbnailId);
        if (thumb is null || thumb.OwnerType != "SERIES" || thumb.OwnerId != seriesId || !System.IO.File.Exists(thumb.FilePath))
            return NotFound();

        return PhysicalFile(thumb.FilePath, thumb.MediaType);
    }

    [HttpPost("komga/api/v1/series/{seriesId}/thumbnails")]
    public async Task<IActionResult> UploadSeriesThumbnail(string seriesId, [FromForm] IFormFile file, [FromQuery] bool selected = true)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms).ConfigureAwait(false);
        var thumbData = ArchiveReader.GenerateThumbnail(ms.ToArray(), Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600);
        if (thumbData is null) return BadRequest(new { message = "Invalid image" });

        var saved = _db.SaveThumbnail("SERIES", seriesId, "USER_UPLOADED", selected, "image/jpeg", thumbData.Value.Width, thumbData.Value.Height, thumbData.Value.JpegBytes);
        _sse.Publish("ThumbnailSeriesAdded", new { seriesId, selected = saved.Selected });

        return Ok(new ThumbnailSeriesDto
        {
            Id = saved.Id,
            SeriesId = seriesId,
            Type = saved.Type,
            Selected = saved.Selected,
            MediaType = saved.MediaType,
            FileSize = saved.FileSize,
            Width = saved.Width,
            Height = saved.Height,
        });
    }

    [HttpPut("komga/api/v1/series/{seriesId}/thumbnails/{thumbnailId}/selected")]
    public async Task<IActionResult> SelectSeriesThumbnail(string seriesId, string thumbnailId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        if (!_db.SelectThumbnail("SERIES", seriesId, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailSeriesAdded", new { seriesId, selected = true });
        return Accepted();
    }

    [HttpDelete("komga/api/v1/series/{seriesId}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> DeleteSeriesThumbnail(string seriesId, string thumbnailId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !_query.IsLibraryAllowed(auth!, sr.LibraryId)) return NotFound();

        if (!_db.DeleteThumbnail("SERIES", seriesId, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailSeriesDeleted", new { seriesId, selected = false });
        return Accepted();
    }
}
