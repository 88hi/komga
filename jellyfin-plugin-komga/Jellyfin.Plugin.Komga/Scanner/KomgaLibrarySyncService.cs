using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Komga.Scanner;

public class KomgaLibrarySyncService : IHostedService, ILibraryPostScanTask
{
    private readonly ILibraryManager _libraryManager;
    private readonly KomgaDb _db;
    private readonly KomgaSseService _sse;
    private readonly ILogger<KomgaLibrarySyncService> _logger;
    private readonly SemaphoreSlim _scanLock = new(1, 1);

    private volatile bool _isScanning;
    public bool IsScanning => _isScanning;

    public KomgaLibrarySyncService(
        ILibraryManager libraryManager,
        KomgaDb db,
        KomgaSseService sse,
        ILogger<KomgaLibrarySyncService> logger)
    {
        _libraryManager = libraryManager;
        _db = db;
        _sse = sse;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
                await ScanAllLibrariesAsync(forceAnalyze: false, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Initial Komga library sync failed");
            }
        }, cancellationToken);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (Plugin.Instance?.Configuration.SyncOnJellyfinScan == false)
        {
            return;
        }

        progress.Report(0);
        await ScanAllLibrariesAsync(forceAnalyze: false, cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    public void QueueScanAll(bool forceAnalyze = false)
    {
        _ = Task.Run(() => ScanAllLibrariesAsync(forceAnalyze, CancellationToken.None));
    }

    public void QueueScanLibrary(string libraryId, bool forceAnalyze = false)
    {
        _ = Task.Run(() => ScanLibraryAsync(libraryId, forceAnalyze, CancellationToken.None));
    }

    public async Task ScanAllLibrariesAsync(bool forceAnalyze = false, CancellationToken ct = default)
    {
        await _scanLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _isScanning = true;
            PublishTaskCount(1);

            var booksLibs = SyncLibrariesFromJellyfin();
            foreach (var lib in booksLibs)
            {
                ct.ThrowIfCancellationRequested();
                await ScanSingleLibraryInternalAsync(lib.Id, lib.Name, lib.Roots, forceAnalyze, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _isScanning = false;
            PublishTaskCount(0);
            _scanLock.Release();
        }
    }

    public async Task ScanLibraryAsync(string libraryId, bool forceAnalyze = false, CancellationToken ct = default)
    {
        await _scanLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _isScanning = true;
            PublishTaskCount(1);

            var booksLibs = SyncLibrariesFromJellyfin();
            var target = booksLibs.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(target.Id))
            {
                await ScanSingleLibraryInternalAsync(target.Id, target.Name, target.Roots, forceAnalyze, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _isScanning = false;
            PublishTaskCount(0);
            _scanLock.Release();
        }
    }

    private List<(string Id, string Name, List<string> Roots)> SyncLibrariesFromJellyfin()
    {
        var virtualFolders = _libraryManager.GetVirtualFolders();
        var booksLibs = new List<(string Id, string Name, List<string> Roots)>();

        foreach (var vf in virtualFolders)
        {
            if (vf.CollectionType != CollectionTypeOptions.books)
            {
                continue;
            }

            var id = !string.IsNullOrWhiteSpace(vf.ItemId)
                ? vf.ItemId
                : KomgaDb.StableId($"lib:{vf.Name}");
            var roots = vf.Locations?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() ?? new List<string>();
            booksLibs.Add((id, vf.Name ?? "Books", roots));
        }

        _db.SyncLibraries(booksLibs);
        return booksLibs;
    }

    internal Task ScanSingleLibraryInternalAsync(
        string libraryId,
        string libraryName,
        List<string> roots,
        bool forceAnalyze,
        CancellationToken ct)
    {
        _logger.LogInformation("Scanning Komga Books library {Name} ({Id})", libraryName, libraryId);

        var existingSeries = _db.GetAllSeriesRows(new[] { libraryId })
            .ToDictionary(s => s.Id, s => s, StringComparer.OrdinalIgnoreCase);
        var existingBooks = _db.GetAllBookRows(new[] { libraryId })
            .ToDictionary(b => b.Id, b => b, StringComparer.OrdinalIgnoreCase);

        var activeSeriesIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activeBookIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var thumbHeight = Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600;

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                _logger.LogWarning("Library root does not exist: {Root}", root);
                continue;
            }

            var rootFull = Path.GetFullPath(root);

            // 1. Files directly in library root => Oneshot Series (Komga rule)
            IEnumerable<string> rootFiles;
            try
            {
                rootFiles = Directory.EnumerateFiles(rootFull)
                    .Where(ArchiveReader.IsSupportedArchive)
                    .OrderBy(f => f, NaturalSortComparer.Instance);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enumerate root files in {Root}", rootFull);
                rootFiles = Enumerable.Empty<string>();
            }

            foreach (var file in rootFiles)
            {
                ct.ThrowIfCancellationRequested();
                var fileInfo = new FileInfo(file);
                var baseName = Path.GetFileNameWithoutExtension(fileInfo.Name);
                var seriesId = KomgaDb.StableId($"oneshot:{libraryId}:{fileInfo.FullName.ToLowerInvariant()}");
                activeSeriesIds.Add(seriesId);

                existingSeries.TryGetValue(seriesId, out var prevSeries);
                var seriesRow = ProcessSeriesAndBooks(
                    libraryId,
                    seriesId,
                    baseName,
                    fileInfo.FullName,
                    oneshot: true,
                    new List<FileInfo> { fileInfo },
                    prevSeries,
                    existingBooks,
                    activeBookIds,
                    forceAnalyze,
                    thumbHeight,
                    ct);
                _db.UpsertSeries(seriesRow);
            }

            // 2. Directories under library root containing comic archives => Series (Komga rule)
            var dirsToVisit = new Queue<string>();
            try
            {
                foreach (var subDir in Directory.EnumerateDirectories(rootFull))
                {
                    dirsToVisit.Enqueue(subDir);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enumerate subdirectories in {Root}", rootFull);
            }

            while (dirsToVisit.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var dir = dirsToVisit.Dequeue();
                var dirName = Path.GetFileName(dir);
                if (string.IsNullOrWhiteSpace(dirName) || dirName.StartsWith('.') || dirName.Equals("@eaDir", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                List<FileInfo> comicFiles;
                try
                {
                    comicFiles = Directory.EnumerateFiles(dir)
                        .Where(ArchiveReader.IsSupportedArchive)
                        .OrderBy(f => f, NaturalSortComparer.Instance)
                        .Select(f => new FileInfo(f))
                        .ToList();

                    foreach (var subDir in Directory.EnumerateDirectories(dir))
                    {
                        dirsToVisit.Enqueue(subDir);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to scan directory {Dir}", dir);
                    continue;
                }

                if (comicFiles.Count == 0)
                {
                    continue;
                }

                var dirInfo = new DirectoryInfo(dir);
                var seriesId = KomgaDb.StableId($"series:{libraryId}:{dirInfo.FullName.ToLowerInvariant()}");
                activeSeriesIds.Add(seriesId);

                existingSeries.TryGetValue(seriesId, out var prevSeries);
                var seriesRow = ProcessSeriesAndBooks(
                    libraryId,
                    seriesId,
                    dirInfo.Name,
                    dirInfo.FullName,
                    oneshot: false,
                    comicFiles,
                    prevSeries,
                    existingBooks,
                    activeBookIds,
                    forceAnalyze,
                    thumbHeight,
                    ct);
                _db.UpsertSeries(seriesRow);
            }
        }

        _db.DeleteMissingBooksForLibrary(libraryId, activeBookIds);
        _db.DeleteMissingSeriesForLibrary(libraryId, activeSeriesIds);

        _sse.Publish("LibraryChanged", new { libraryId });
        _logger.LogInformation("Finished scanning Komga Books library {Name}: {Series} series, {Books} books",
            libraryName, activeSeriesIds.Count, activeBookIds.Count);

        return Task.CompletedTask;
    }

    private KomgaSeriesRow ProcessSeriesAndBooks(
        string libraryId,
        string seriesId,
        string seriesName,
        string seriesPath,
        bool oneshot,
        List<FileInfo> comicFiles,
        KomgaSeriesRow? prevSeries,
        Dictionary<string, KomgaBookRow> existingBooks,
        HashSet<string> activeBookIds,
        bool forceAnalyze,
        int thumbHeight,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var maxFileMtime = DateTime.MinValue;

        // Ensure parent series row exists in SQLite BEFORE upserting any books (books.series_id FK -> series.id)
        if (prevSeries is null)
        {
            _db.UpsertSeries(new KomgaSeriesRow
            {
                Id = seriesId,
                LibraryId = libraryId,
                Name = seriesName,
                Url = seriesPath,
                Oneshot = oneshot,
                Deleted = false,
                Created = now,
                LastModified = now,
                FileLastModified = now,
                Metadata = new SeriesMetadataDto
                {
                    Status = "ONGOING",
                    Title = seriesName,
                    TitleSort = seriesName,
                    Created = now,
                    LastModified = now,
                },
            });
        }

        for (var i = 0; i < comicFiles.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var fi = comicFiles[i];
            var fileMtime = fi.LastWriteTimeUtc;
            if (fileMtime > maxFileMtime) maxFileMtime = fileMtime;

            var bookId = KomgaDb.StableId($"book:{libraryId}:{fi.FullName.ToLowerInvariant()}");
            activeBookIds.Add(bookId);

            existingBooks.TryGetValue(bookId, out var prevBook);
            var isFirstBook = i == 0;
            var fileUnchanged = !forceAnalyze
                && prevBook is not null
                && prevBook.SizeBytes == fi.Length
                && Math.Abs((prevBook.FileLastModified - fileMtime).TotalSeconds) <= 2
                && prevBook.Media.Status == "READY";

            if (fileUnchanged && prevBook is not null)
            {
                if (prevBook.Number != i + 1)
                {
                    _db.UpsertBook(new KomgaBookRow
                    {
                        Id = prevBook.Id,
                        SeriesId = seriesId,
                        LibraryId = libraryId,
                        Name = prevBook.Name,
                        Url = fi.FullName,
                        Number = i + 1,
                        Oneshot = oneshot,
                        Deleted = false,
                        SizeBytes = prevBook.SizeBytes,
                        FileHash = prevBook.FileHash,
                        Created = prevBook.Created,
                        LastModified = now,
                        FileLastModified = fileMtime,
                        Media = prevBook.Media,
                        Pages = prevBook.Pages,
                        Metadata = prevBook.Metadata,
                    });
                }

                // Only ensure poster thumbnail on the first book of the series
                if (isFirstBook && _db.GetThumbnails("BOOK", bookId).Count == 0)
                {
                    EnsureFirstBookThumbnail(bookId, fi.FullName, thumbHeight);
                }
                continue;
            }

            // Ultra-fast simplified scan:
            // - Use filename (without extension) as book name/title
            // - Do NOT open/decompress every archive during scan; pages are indexed lazily on first read
            // - Only extract cover poster from the 1st book of each series; other books share that poster
            var baseName = Path.GetFileNameWithoutExtension(fi.Name);
            var preservedPages = !forceAnalyze && prevBook is not null && prevBook.SizeBytes == fi.Length
                ? prevBook.Pages
                : new List<PageDto>();

            var media = new MediaDto
            {
                Status = "READY",
                MediaType = ArchiveReader.GetArchiveMediaType(fi.FullName),
                PagesCount = preservedPages.Count,
                Comment = string.Empty,
                MediaProfile = "DIVINA",
            };

            var prevMeta = prevBook?.Metadata;
            var bookMeta = new BookMetadataDto
            {
                Title = prevMeta?.TitleLock == true ? prevMeta.Title : baseName,
                TitleLock = prevMeta?.TitleLock ?? false,
                Summary = prevMeta?.Summary ?? string.Empty,
                SummaryLock = prevMeta?.SummaryLock ?? false,
                Number = prevMeta?.NumberLock == true ? prevMeta.Number : (i + 1).ToString(),
                NumberLock = prevMeta?.NumberLock ?? false,
                NumberSort = prevMeta?.NumberSortLock == true ? prevMeta.NumberSort : (i + 1),
                NumberSortLock = prevMeta?.NumberSortLock ?? false,
                ReleaseDate = prevMeta?.ReleaseDate,
                ReleaseDateLock = prevMeta?.ReleaseDateLock ?? false,
                Authors = prevMeta?.Authors ?? new List<AuthorDto>(),
                AuthorsLock = prevMeta?.AuthorsLock ?? false,
                Tags = prevMeta?.Tags ?? new List<string>(),
                TagsLock = prevMeta?.TagsLock ?? false,
                Isbn = prevMeta?.Isbn ?? string.Empty,
                IsbnLock = prevMeta?.IsbnLock ?? false,
                Links = prevMeta?.Links ?? new List<WebLinkDto>(),
                LinksLock = prevMeta?.LinksLock ?? false,
                NotableEntities = prevMeta?.NotableEntities ?? new List<NotableEntityDto>(),
                NotableEntitiesLock = prevMeta?.NotableEntitiesLock ?? false,
                Created = prevMeta?.Created ?? now,
                LastModified = now,
            };

            var bookRow = new KomgaBookRow
            {
                Id = bookId,
                SeriesId = seriesId,
                LibraryId = libraryId,
                Name = baseName,
                Url = fi.FullName,
                Number = i + 1,
                Oneshot = oneshot,
                Deleted = false,
                SizeBytes = fi.Length,
                FileHash = string.Empty,
                Created = prevBook?.Created ?? now,
                LastModified = now,
                FileLastModified = fileMtime,
                Media = media,
                Pages = preservedPages,
                Metadata = bookMeta,
            };

            _db.UpsertBook(bookRow);

            if (isFirstBook)
            {
                EnsureFirstBookThumbnail(bookId, fi.FullName, thumbHeight);
            }
        }

        if (maxFileMtime == DateTime.MinValue) maxFileMtime = now;

        var prevSeriesMeta = prevSeries?.Metadata;
        var title = prevSeriesMeta?.TitleLock == true ? prevSeriesMeta.Title : seriesName;

        var seriesMeta = new SeriesMetadataDto
        {
            Status = prevSeriesMeta?.StatusLock == true ? prevSeriesMeta.Status : (prevSeriesMeta?.Status ?? "ONGOING"),
            StatusLock = prevSeriesMeta?.StatusLock ?? false,
            Title = title,
            TitleLock = prevSeriesMeta?.TitleLock ?? false,
            TitleSort = prevSeriesMeta?.TitleSortLock == true ? prevSeriesMeta.TitleSort : title,
            TitleSortLock = prevSeriesMeta?.TitleSortLock ?? false,
            Summary = prevSeriesMeta?.Summary ?? string.Empty,
            SummaryLock = prevSeriesMeta?.SummaryLock ?? false,
            ReadingDirection = prevSeriesMeta?.ReadingDirection ?? string.Empty,
            ReadingDirectionLock = prevSeriesMeta?.ReadingDirectionLock ?? false,
            Publisher = prevSeriesMeta?.Publisher ?? string.Empty,
            PublisherLock = prevSeriesMeta?.PublisherLock ?? false,
            AgeRating = prevSeriesMeta?.AgeRating,
            AgeRatingLock = prevSeriesMeta?.AgeRatingLock ?? false,
            Language = prevSeriesMeta?.Language ?? string.Empty,
            LanguageLock = prevSeriesMeta?.LanguageLock ?? false,
            Genres = prevSeriesMeta?.Genres ?? new List<string>(),
            GenresLock = prevSeriesMeta?.GenresLock ?? false,
            Tags = prevSeriesMeta?.Tags ?? new List<string>(),
            TagsLock = prevSeriesMeta?.TagsLock ?? false,
            TotalBookCount = prevSeriesMeta?.TotalBookCount,
            TotalBookCountLock = prevSeriesMeta?.TotalBookCountLock ?? false,
            SharingLabels = prevSeriesMeta?.SharingLabels ?? new List<string>(),
            SharingLabelsLock = prevSeriesMeta?.SharingLabelsLock ?? false,
            Links = prevSeriesMeta?.Links ?? new List<WebLinkDto>(),
            LinksLock = prevSeriesMeta?.LinksLock ?? false,
            AlternateTitles = prevSeriesMeta?.AlternateTitles ?? new List<AlternateTitleDto>(),
            AlternateTitlesLock = prevSeriesMeta?.AlternateTitlesLock ?? false,
            Created = prevSeriesMeta?.Created ?? now,
            LastModified = now,
        };

        return new KomgaSeriesRow
        {
            Id = seriesId,
            LibraryId = libraryId,
            Name = seriesName,
            Url = seriesPath,
            Oneshot = oneshot,
            Deleted = false,
            Created = prevSeries?.Created ?? now,
            LastModified = now,
            FileLastModified = maxFileMtime,
            Metadata = seriesMeta,
        };
    }

    private void EnsureFirstBookThumbnail(string bookId, string filePath, int maxHeight)
    {
        try
        {
            var pageBytes = ArchiveReader.ReadFirstImageBytes(filePath);
            if (pageBytes is null || pageBytes.Length == 0) return;

            var thumb = ArchiveReader.GenerateThumbnail(pageBytes, maxHeight);
            if (thumb is null) return;

            var existingThumbs = _db.GetThumbnails("BOOK", bookId);
            var hasSelectedUserThumb = existingThumbs.Any(t => t.Type != "GENERATED" && t.Selected);
            var genId = $"gen_{bookId}";

            _db.SaveThumbnail(
                ownerType: "BOOK",
                ownerId: bookId,
                type: "GENERATED",
                selected: !hasSelectedUserThumb,
                mediaType: "image/jpeg",
                width: thumb.Value.Width,
                height: thumb.Value.Height,
                bytes: thumb.Value.JpegBytes,
                fixedId: genId);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to generate first-book poster thumbnail for book {BookId}", bookId);
        }
    }

    private void PublishTaskCount(int count)
    {
        _sse.Publish("TaskQueueStatus", new
        {
            count,
            countByType = count > 0
                ? new Dictionary<string, int> { ["SCAN_LIBRARY"] = count }
                : new Dictionary<string, int>(),
        });
    }
}
