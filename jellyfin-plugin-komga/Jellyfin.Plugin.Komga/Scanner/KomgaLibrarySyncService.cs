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

            var booksLibs = GetLibrariesToScan();
            foreach (var lib in booksLibs)
            {
                ct.ThrowIfCancellationRequested();
                await ScanSingleLibraryInternalAsync(lib.Id, lib.Name, lib.Roots, lib.ScanDepth, forceAnalyze, ct, lib.PosterMode).ConfigureAwait(false);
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

            var booksLibs = GetLibrariesToScan();
            var target = booksLibs.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(target.Id))
            {
                await ScanSingleLibraryInternalAsync(target.Id, target.Name, target.Roots, target.ScanDepth, forceAnalyze, ct, target.PosterMode).ConfigureAwait(false);
            }
        }
        finally
        {
            _isScanning = false;
            PublishTaskCount(0);
            _scanLock.Release();
        }
    }

    private List<(string Id, string Name, List<string> Roots, int ScanDepth, string PosterMode)> GetLibrariesToScan()
    {
        if (Plugin.Instance?.Configuration.AutoSyncJellyfinBooks == true)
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

            if (booksLibs.Count > 0)
            {
                _db.SyncLibraries(booksLibs);
            }
        }

        return _db.GetLibraries()
            .Select(l => (l.Dto.Id, l.Dto.Name, l.Roots, l.Dto.ScanDepth, l.Dto.PosterMode))
            .ToList();
    }

    private static bool IsIgnoredDirectory(string dirPath)
    {
        var dirName = Path.GetFileName(dirPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrWhiteSpace(dirName)
            || dirName.StartsWith('.')
            || dirName.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
            || dirName.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
            || dirName.Equals("@Recycle", StringComparison.OrdinalIgnoreCase);
    }

    private List<string> EnumerateSubdirectoriesSafe(string dirPath)
    {
        try
        {
            return Directory.EnumerateDirectories(dirPath)
                .Where(d => !IsIgnoredDirectory(d))
                .OrderBy(d => d, NaturalSortComparer.Instance)
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate subdirectories in {Dir}", dirPath);
            return new List<string>();
        }
    }

    private List<FileInfo> EnumerateDirectArchivesSafe(string dirPath)
    {
        try
        {
            return Directory.EnumerateFiles(dirPath)
                .Where(ArchiveReader.IsSupportedArchive)
                .OrderBy(f => f, NaturalSortComparer.Instance)
                .Select(f => new FileInfo(f))
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate archive files in {Dir}", dirPath);
            return new List<FileInfo>();
        }
    }

    private List<FileInfo> EnumerateArchivesRecursivelySafe(string rootDir)
    {
        var result = new List<FileInfo>();
        var queue = new Queue<string>();
        queue.Enqueue(rootDir);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            result.AddRange(EnumerateDirectArchivesSafe(current));
            foreach (var subDir in EnumerateSubdirectoriesSafe(current))
            {
                queue.Enqueue(subDir);
            }
        }

        return result
            .OrderBy(f => f.FullName, NaturalSortComparer.Instance)
            .ToList();
    }

    internal Task ScanSingleLibraryInternalAsync(
        string libraryId,
        string libraryName,
        List<string> roots,
        int scanDepth,
        bool forceAnalyze,
        CancellationToken ct,
        string posterMode = "FIRST_BOOK")
    {
        var normalizedDepth = KomgaDb.NormalizeScanDepth(scanDepth);
        var extractEachBookPoster = string.Equals(posterMode, "OWN_FIRST_PAGE", StringComparison.OrdinalIgnoreCase);
        _logger.LogInformation("Scanning Komga library {Name} ({Id}) with depth={Depth}, posterMode={PosterMode}", libraryName, libraryId, normalizedDepth, posterMode);

        var existingSeries = _db.GetAllSeriesRows(new[] { libraryId })
            .ToDictionary(s => s.Id, s => s, StringComparer.OrdinalIgnoreCase);
        var existingBooks = _db.GetAllBookRows(new[] { libraryId })
            .ToDictionary(b => b.Id, b => b, StringComparer.OrdinalIgnoreCase);

        var activeSeriesIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activeBookIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var thumbHeight = Plugin.Instance?.Configuration.ThumbnailMaxHeight ?? 600;

        void RegisterOneshot(FileInfo fileInfo)
        {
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
                extractEachBookPoster,
                thumbHeight,
                ct);
            _db.UpsertSeries(seriesRow);
        }

        void RegisterDirectorySeries(string seriesDir, List<FileInfo> comicFiles)
        {
            if (comicFiles.Count == 0) return;

            var dirInfo = new DirectoryInfo(seriesDir);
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
                extractEachBookPoster,
                thumbHeight,
                ct);
            _db.UpsertSeries(seriesRow);
        }

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                _logger.LogWarning("Library root does not exist: {Root}", root);
                continue;
            }

            var rootFull = Path.GetFullPath(root);

            // Files directly in library root => Oneshot Series (Komga rule)
            foreach (var fileInfo in EnumerateDirectArchivesSafe(rootFull))
            {
                ct.ThrowIfCancellationRequested();
                RegisterOneshot(fileInfo);
            }

            if (normalizedDepth == 1)
            {
                // Level-1 folders: each direct child folder under root is 1 Series (collects all archives inside recursively)
                foreach (var level1Dir in EnumerateSubdirectoriesSafe(rootFull))
                {
                    ct.ThrowIfCancellationRequested();
                    var files = EnumerateArchivesRecursivelySafe(level1Dir);
                    RegisterDirectorySeries(level1Dir, files);
                }
            }
            else if (normalizedDepth == 2)
            {
                // Level-2 folders: root / level1 category / level2 series folder
                foreach (var level1Dir in EnumerateSubdirectoriesSafe(rootFull))
                {
                    ct.ThrowIfCancellationRequested();

                    foreach (var fileInfo in EnumerateDirectArchivesSafe(level1Dir))
                    {
                        ct.ThrowIfCancellationRequested();
                        RegisterOneshot(fileInfo);
                    }

                    foreach (var level2Dir in EnumerateSubdirectoriesSafe(level1Dir))
                    {
                        ct.ThrowIfCancellationRequested();
                        var files = EnumerateArchivesRecursivelySafe(level2Dir);
                        RegisterDirectorySeries(level2Dir, files);
                    }
                }
            }
            else
            {
                // Auto recursive (depth 0): every directory that directly contains comic archives becomes a Series
                var dirsToVisit = new Queue<string>(EnumerateSubdirectoriesSafe(rootFull));
                while (dirsToVisit.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var dir = dirsToVisit.Dequeue();

                    var comicFiles = EnumerateDirectArchivesSafe(dir);
                    foreach (var subDir in EnumerateSubdirectoriesSafe(dir))
                    {
                        dirsToVisit.Enqueue(subDir);
                    }

                    RegisterDirectorySeries(dir, comicFiles);
                }
            }
        }

        _db.DeleteMissingBooksForLibrary(libraryId, activeBookIds);
        _db.DeleteMissingSeriesForLibrary(libraryId, activeSeriesIds);

        _sse.Publish("LibraryChanged", new { libraryId });
        _logger.LogInformation("Finished scanning Komga library {Name}: {Series} series, {Books} books",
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
        bool extractEachBookPoster,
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
            var shouldGenerateThumb = i == 0 || extractEachBookPoster;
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

                // Extract poster for 1st book (or every book when library posterMode is OWN_FIRST_PAGE)
                if (shouldGenerateThumb && _db.GetThumbnails("BOOK", bookId).Count == 0)
                {
                    EnsureFirstBookThumbnail(bookId, fi.FullName, thumbHeight);
                }
                continue;
            }

            // Ultra-fast simplified scan:
            // - Use filename (without extension) as book name/title
            // - Do NOT open/decompress every archive during scan; pages are indexed lazily on first read
            // - Poster extraction follows library PosterMode (1st book only or each book's 1st image)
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

            if (shouldGenerateThumb)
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
