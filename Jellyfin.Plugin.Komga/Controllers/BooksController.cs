using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class BooksController : KomgaControllerBase
{
    private readonly KomgaDb _db;
    private readonly KomgaQueryService _query;
    private readonly KomgaLibrarySyncService _syncService;
    private readonly KomgaSseService _sse;

    public BooksController(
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

    [HttpPost("komga/api/v1/books/list")]
    public async Task<IActionResult> GetBooksList([FromBody] SearchRequestDto? search)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var sort = ExtractSort(Request.Query);
        var items = _query.SearchBooks(auth!, search, sort);
        return Ok(PageDto<BookDto>.FromList(items, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/books/latest")]
    public async Task<IActionResult> GetBooksLatest()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var items = _query.GetAllVisibleBooks(auth!)
            .Where(b => !b.Deleted)
            .OrderByDescending(b => b.Created)
            .ToList();
        return Ok(PageDto<BookDto>.FromList(items, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/books/ondeck")]
    public async Task<IActionResult> GetBooksOnDeck()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libraryIds = ExtractQueryStringList(Request.Query, "library_id");
        var (page, size, unpaged) = ExtractPaging(Request.Query);

        var books = _query.GetAllVisibleBooks(auth!)
            .Where(b => !b.Deleted)
            .Where(b => libraryIds.Count == 0 || libraryIds.Contains(b.LibraryId, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var onDeck = new List<(BookDto Book, DateTime LastRead)>();
        foreach (var group in books.GroupBy(b => b.SeriesId))
        {
            var ordered = group.OrderBy(b => b.Metadata.NumberSort).ThenBy(b => b.Number).ToList();
            var hasRead = ordered.Any(b => b.ReadProgress?.Completed == true);
            var hasInProgress = ordered.Any(b => b.ReadProgress is not null && !b.ReadProgress.Completed);
            if (!hasRead || hasInProgress) continue;

            var firstUnread = ordered.FirstOrDefault(b => b.ReadProgress is null);
            if (firstUnread is null) continue;

            var lastReadDate = ordered
                .Where(b => b.ReadProgress is not null)
                .Max(b => b.ReadProgress!.ReadDate);
            onDeck.Add((firstUnread, lastReadDate));
        }

        var sorted = onDeck.OrderByDescending(x => x.LastRead).Select(x => x.Book).ToList();
        return Ok(PageDto<BookDto>.FromList(sorted, page, size, unpaged));
    }

    [HttpGet("komga/api/v1/books/{bookId}")]
    public async Task<IActionResult> GetBookById(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var book = _query.GetBookById(auth!, bookId);
        return book is null ? NotFound() : Ok(book);
    }

    [HttpGet("komga/api/v1/books/{bookId}/previous")]
    public async Task<IActionResult> GetPreviousBook(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var book = _query.GetBookById(auth!, bookId);
        if (book is null) return NotFound();

        var seriesBooks = _db.GetBooksBySeries(book.SeriesId)
            .OrderBy(b => b.Metadata.NumberSort)
            .ThenBy(b => b.Number)
            .ToList();
        var idx = seriesBooks.FindIndex(b => string.Equals(b.Id, bookId, StringComparison.OrdinalIgnoreCase));
        if (idx <= 0) return NotFound();

        var prev = _query.GetBookById(auth!, seriesBooks[idx - 1].Id);
        return prev is null ? NotFound() : Ok(prev);
    }

    [HttpGet("komga/api/v1/books/{bookId}/next")]
    public async Task<IActionResult> GetNextBook(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var book = _query.GetBookById(auth!, bookId);
        if (book is null) return NotFound();

        var seriesBooks = _db.GetBooksBySeries(book.SeriesId)
            .OrderBy(b => b.Metadata.NumberSort)
            .ThenBy(b => b.Number)
            .ToList();
        var idx = seriesBooks.FindIndex(b => string.Equals(b.Id, bookId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0 || idx >= seriesBooks.Count - 1) return NotFound();

        var next = _query.GetBookById(auth!, seriesBooks[idx + 1].Id);
        return next is null ? NotFound() : Ok(next);
    }

    [HttpGet("komga/api/v1/books/{bookId}/readlists")]
    public async Task<IActionResult> GetBookReadLists(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var book = _query.GetBookById(auth!, bookId);
        if (book is null) return NotFound();

        var rls = _db.GetReadLists()
            .Where(r => r.BookIds.Contains(bookId, StringComparer.OrdinalIgnoreCase))
            .ToList();
        return Ok(rls);
    }

    private KomgaBookRow EnsurePagesAnalyzed(KomgaBookRow br)
    {
        if (br.Pages.Count > 0 || !System.IO.File.Exists(br.Url))
        {
            return br;
        }

        try
        {
            var analysis = ArchiveReader.Analyze(br.Url, analyzeDimensions: false);
            var updated = new KomgaBookRow
            {
                Id = br.Id,
                SeriesId = br.SeriesId,
                LibraryId = br.LibraryId,
                Name = br.Name,
                Url = br.Url,
                Number = br.Number,
                Oneshot = br.Oneshot,
                Deleted = br.Deleted,
                SizeBytes = br.SizeBytes,
                FileHash = br.FileHash,
                Created = br.Created,
                LastModified = DateTime.UtcNow,
                FileLastModified = br.FileLastModified,
                Media = new MediaDto
                {
                    Status = analysis.Pages.Count > 0 ? "READY" : "ERROR",
                    MediaType = analysis.MediaType,
                    PagesCount = analysis.Pages.Count,
                    Comment = analysis.Pages.Count == 0 ? "No image pages found" : string.Empty,
                    MediaProfile = "DIVINA",
                },
                Pages = analysis.Pages,
                Metadata = br.Metadata,
            };
            _db.UpsertBook(updated);
            return updated;
        }
        catch
        {
            return br;
        }
    }

    [HttpGet("komga/api/v1/books/{bookId}/pages")]
    public async Task<IActionResult> GetBookPages(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        br = EnsurePagesAnalyzed(br);
        return Ok(br.Pages);
    }

    [HttpGet("komga/api/v1/books/{bookId}/pages/{pageNumber:int}")]
    public async Task<IActionResult> GetBookPage(string bookId, int pageNumber, [FromQuery] string? convert = null)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();
        if (!System.IO.File.Exists(br.Url)) return NotFound();

        br = EnsurePagesAnalyzed(br);
        var page = br.Pages.FirstOrDefault(p => p.Number == pageNumber);
        if (page is null) return NotFound();

        var bytes = ArchiveReader.ReadPageBytes(br.Url, page.FileName);
        if (bytes is null) return NotFound();

        var contentType = page.MediaType;
        if (!string.IsNullOrWhiteSpace(convert))
        {
            var converted = ArchiveReader.ConvertImage(bytes, convert);
            if (converted is not null)
            {
                bytes = converted.Value.Bytes;
                contentType = converted.Value.MediaType;
            }
        }

        Response.Headers.CacheControl = "private, max-age=86400";
        return File(bytes, contentType);
    }

    [HttpGet("komga/api/v1/books/{bookId}/pages/{pageNumber:int}/thumbnail")]
    public async Task<IActionResult> GetBookPageThumbnail(string bookId, int pageNumber)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();
        if (!System.IO.File.Exists(br.Url)) return NotFound();

        br = EnsurePagesAnalyzed(br);
        var page = br.Pages.FirstOrDefault(p => p.Number == pageNumber);
        if (page is null) return NotFound();

        var bytes = ArchiveReader.ReadPageBytes(br.Url, page.FileName);
        if (bytes is null) return NotFound();

        var thumb = ArchiveReader.GenerateThumbnail(bytes, 300);
        if (thumb is null) return File(bytes, page.MediaType);

        Response.Headers.CacheControl = "private, max-age=86400";
        return File(thumb.Value.JpegBytes, "image/jpeg");
    }

    [HttpGet("komga/api/v1/books/{bookId}/file")]
    public async Task<IActionResult> DownloadBookFile(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;
        if (!auth!.CanDownload) return StatusCode(403);

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth, br.LibraryId)) return NotFound();
        if (!System.IO.File.Exists(br.Url)) return NotFound();

        var fileName = Path.GetFileName(br.Url);
        return PhysicalFile(br.Url, br.Media.MediaType, fileName, enableRangeProcessing: true);
    }

    [HttpPatch("komga/api/v1/books/{bookId}/read-progress")]
    public async Task<IActionResult> MarkBookReadProgress(string bookId, [FromBody] ReadProgressUpdateDto dto)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        var pagesCount = Math.Max(1, br.Media.PagesCount);
        var completed = dto.Completed ?? (dto.Page.HasValue && dto.Page.Value >= pagesCount);
        var page = dto.Page ?? (completed ? pagesCount : 1);
        page = Math.Clamp(page, 1, pagesCount);

        _db.UpsertReadProgress(bookId, auth!.KomgaUser.Id, page, completed);
        _query.SyncReadProgressToJellyfin(auth, br.Url, completed);

        _sse.Publish("ReadProgressChanged", new { bookId, userId = auth.KomgaUser.Id });
        _sse.Publish("ReadProgressSeriesChanged", new { seriesId = br.SeriesId, userId = auth.KomgaUser.Id });
        return NoContent();
    }

    [HttpDelete("komga/api/v1/books/{bookId}/read-progress")]
    public async Task<IActionResult> DeleteBookReadProgress(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        _db.DeleteReadProgress(bookId, auth!.KomgaUser.Id);
        _query.SyncReadProgressToJellyfin(auth, br.Url, completed: false);

        _sse.Publish("ReadProgressDeleted", new { bookId, userId = auth.KomgaUser.Id });
        _sse.Publish("ReadProgressSeriesChanged", new { seriesId = br.SeriesId, userId = auth.KomgaUser.Id });
        return NoContent();
    }

    [HttpPatch("komga/api/v1/books/{bookId}/metadata")]
    public async Task<IActionResult> UpdateBookMetadata(string bookId, [FromBody] BookMetadataUpdateDto update)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        var m = br.Metadata;
        if (update.Title is not null) m.Title = update.Title;
        if (update.TitleLock.HasValue) m.TitleLock = update.TitleLock.Value;
        if (update.Summary is not null) m.Summary = update.Summary;
        if (update.SummaryLock.HasValue) m.SummaryLock = update.SummaryLock.Value;
        if (update.Number is not null) m.Number = update.Number;
        if (update.NumberLock.HasValue) m.NumberLock = update.NumberLock.Value;
        if (update.NumberSort.HasValue) m.NumberSort = update.NumberSort.Value;
        if (update.NumberSortLock.HasValue) m.NumberSortLock = update.NumberSortLock.Value;
        if (update.ReleaseDate.HasValue) m.ReleaseDate = update.ReleaseDate.Value;
        if (update.ReleaseDateLock.HasValue) m.ReleaseDateLock = update.ReleaseDateLock.Value;
        if (update.Authors is not null) m.Authors = update.Authors;
        if (update.AuthorsLock.HasValue) m.AuthorsLock = update.AuthorsLock.Value;
        if (update.Tags is not null) m.Tags = update.Tags;
        if (update.TagsLock.HasValue) m.TagsLock = update.TagsLock.Value;
        if (update.Isbn is not null) m.Isbn = update.Isbn;
        if (update.IsbnLock.HasValue) m.IsbnLock = update.IsbnLock.Value;
        if (update.Links is not null) m.Links = update.Links;
        if (update.LinksLock.HasValue) m.LinksLock = update.LinksLock.Value;
        m.LastModified = DateTime.UtcNow;

        _db.UpsertBook(new KomgaBookRow
        {
            Id = br.Id,
            SeriesId = br.SeriesId,
            LibraryId = br.LibraryId,
            Name = br.Name,
            Url = br.Url,
            Number = br.Number,
            Oneshot = br.Oneshot,
            Deleted = br.Deleted,
            SizeBytes = br.SizeBytes,
            FileHash = br.FileHash,
            Created = br.Created,
            LastModified = DateTime.UtcNow,
            FileLastModified = br.FileLastModified,
            Media = br.Media,
            Pages = br.Pages,
            Metadata = m,
        });

        _sse.Publish("BookChanged", new { bookId = br.Id, seriesId = br.SeriesId, libraryId = br.LibraryId });
        return NoContent();
    }

    [HttpPost("komga/api/v1/books/{bookId}/analyze")]
    [HttpPost("komga/api/v1/books/{bookId}/metadata/refresh")]
    public async Task<IActionResult> AnalyzeBook(string bookId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        _syncService.QueueScanLibrary(br.LibraryId, forceAnalyze: true);
        return Accepted();
    }

    [HttpGet("komga/api/v1/books/{bookId}/thumbnail")]
    public async Task<IActionResult> GetBookThumbnail(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        var posterMode = _db.GetLibraryById(br.LibraryId)?.Dto.PosterMode ?? "FIRST_BOOK";
        var isOwnFirstPageMode = string.Equals(posterMode, "OWN_FIRST_PAGE", StringComparison.OrdinalIgnoreCase);
        var maxThumbHeight = Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600;

        if (isOwnFirstPageMode)
        {
            // 1. Each book uses its own first image (or user-uploaded cover)
            var ownThumb = _db.GetSelectedThumbnail("BOOK", bookId);
            if (ownThumb is not null && System.IO.File.Exists(ownThumb.FilePath))
            {
                Response.Headers.CacheControl = "private, max-age=86400";
                return PhysicalFile(ownThumb.FilePath, ownThumb.MediaType);
            }

            if (System.IO.File.Exists(br.Url))
            {
                var pageBytes = ArchiveReader.ReadFirstImageBytes(br.Url);
                if (pageBytes is not null)
                {
                    var gen = ArchiveReader.GenerateThumbnail(pageBytes, maxThumbHeight);
                    if (gen is not null)
                    {
                        var saved = _db.SaveThumbnail("BOOK", br.Id, "GENERATED", true, "image/jpeg", gen.Value.Width, gen.Value.Height, gen.Value.JpegBytes, $"gen_{br.Id}");
                        Response.Headers.CacheControl = "private, max-age=86400";
                        return PhysicalFile(saved.FilePath, saved.MediaType);
                    }
                }
            }

            var fallbackSeriesThumb = _db.GetSelectedThumbnail("SERIES", br.SeriesId);
            if (fallbackSeriesThumb is not null && System.IO.File.Exists(fallbackSeriesThumb.FilePath))
            {
                Response.Headers.CacheControl = "private, max-age=86400";
                return PhysicalFile(fallbackSeriesThumb.FilePath, fallbackSeriesThumb.MediaType);
            }

            return NotFound();
        }

        // FIRST_BOOK mode:
        // 1. User-uploaded book cover if explicitly set
        var thumb = _db.GetSelectedThumbnail("BOOK", bookId);
        if (thumb is not null && !string.Equals(thumb.Type, "GENERATED", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(thumb.FilePath))
        {
            Response.Headers.CacheControl = "private, max-age=86400";
            return PhysicalFile(thumb.FilePath, thumb.MediaType);
        }

        // 2. Series-level custom poster if set
        var seriesThumb = _db.GetSelectedThumbnail("SERIES", br.SeriesId);
        if (seriesThumb is not null && System.IO.File.Exists(seriesThumb.FilePath))
        {
            Response.Headers.CacheControl = "private, max-age=86400";
            return PhysicalFile(seriesThumb.FilePath, seriesThumb.MediaType);
        }

        // 3. Reference the 1st book's poster in the same series (only ever extract cover from the 1st book)
        var firstBook = _db.GetBooksBySeries(br.SeriesId)
            .OrderBy(b => b.Metadata.NumberSort)
            .ThenBy(b => b.Number)
            .FirstOrDefault() ?? br;

        var firstThumb = _db.GetSelectedThumbnail("BOOK", firstBook.Id);
        if (firstThumb is not null && System.IO.File.Exists(firstThumb.FilePath))
        {
            Response.Headers.CacheControl = "private, max-age=86400";
            return PhysicalFile(firstThumb.FilePath, firstThumb.MediaType);
        }

        if (System.IO.File.Exists(firstBook.Url))
        {
            var pageBytes = ArchiveReader.ReadFirstImageBytes(firstBook.Url);
            if (pageBytes is not null)
            {
                var gen = ArchiveReader.GenerateThumbnail(pageBytes, maxThumbHeight);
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

    [HttpGet("komga/api/v1/books/{bookId}/thumbnails")]
    public async Task<IActionResult> GetBookThumbnails(string bookId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        var list = _db.GetThumbnails("BOOK", bookId)
            .Select(t => new ThumbnailBookDto
            {
                Id = t.Id,
                BookId = bookId,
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

    [HttpGet("komga/api/v1/books/{bookId}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> GetBookThumbnailById(string bookId, string thumbnailId)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        var thumb = _db.GetThumbnailById(thumbnailId);
        if (thumb is null || thumb.OwnerType != "BOOK" || thumb.OwnerId != bookId || !System.IO.File.Exists(thumb.FilePath))
            return NotFound();

        return PhysicalFile(thumb.FilePath, thumb.MediaType);
    }

    [HttpPost("komga/api/v1/books/{bookId}/thumbnails")]
    public async Task<IActionResult> UploadBookThumbnail(string bookId, [FromForm] IFormFile file, [FromQuery] bool selected = true)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms).ConfigureAwait(false);
        var thumbData = ArchiveReader.GenerateThumbnail(ms.ToArray(), Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600);
        if (thumbData is null) return BadRequest(new { message = "Invalid image" });

        var saved = _db.SaveThumbnail("BOOK", bookId, "USER_UPLOADED", selected, "image/jpeg", thumbData.Value.Width, thumbData.Value.Height, thumbData.Value.JpegBytes);
        _sse.Publish("ThumbnailBookAdded", new { bookId, seriesId = br.SeriesId, selected = saved.Selected });

        return Ok(new ThumbnailBookDto
        {
            Id = saved.Id,
            BookId = bookId,
            Type = saved.Type,
            Selected = saved.Selected,
            MediaType = saved.MediaType,
            FileSize = saved.FileSize,
            Width = saved.Width,
            Height = saved.Height,
        });
    }

    [HttpPut("komga/api/v1/books/{bookId}/thumbnails/{thumbnailId}/selected")]
    public async Task<IActionResult> SelectBookThumbnail(string bookId, string thumbnailId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        if (!_db.SelectThumbnail("BOOK", bookId, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailBookAdded", new { bookId, seriesId = br.SeriesId, selected = true });
        return Accepted();
    }

    [HttpDelete("komga/api/v1/books/{bookId}/thumbnails/{thumbnailId}")]
    public async Task<IActionResult> DeleteBookThumbnail(string bookId, string thumbnailId)
    {
        var (auth, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var br = _db.GetBookRow(bookId);
        if (br is null || !_query.IsLibraryAllowed(auth!, br.LibraryId)) return NotFound();

        if (!_db.DeleteThumbnail("BOOK", bookId, thumbnailId)) return NotFound();
        _sse.Publish("ThumbnailBookDeleted", new { bookId, seriesId = br.SeriesId, selected = false });
        return Accepted();
    }
}
