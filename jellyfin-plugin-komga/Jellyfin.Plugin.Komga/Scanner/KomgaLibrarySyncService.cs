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
        var parsedBookInfos = new List<ComicInfoMetadata>();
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
            var needsAnalyze = forceAnalyze
                || prevBook is null
                || prevBook.SizeBytes != fi.Length
                || Math.Abs((prevBook.FileLastModified - fileMtime).TotalSeconds) > 2
                || prevBook.Media.Status != "READY";

            if (!needsAnalyze && prevBook is not null)
            {
                // Ensure number order stays consistent if files were added/removed
                if (prevBook.Number != i + 1)
                {
                    var renumbered = new KomgaBookRow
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
                    };
                    _db.UpsertBook(renumbered);
                }

                // Ensure generated thumbnail exists
                if (_db.GetThumbnails("BOOK", bookId).Count == 0 && prevBook.Pages.Count > 0)
                {
                    EnsureBookThumbnail(bookId, fi.FullName, prevBook.Pages[0].FileName, thumbHeight);
                }
                continue;
            }

            var baseName = Path.GetFileNameWithoutExtension(fi.Name);
            ArchiveAnalysisResult? analysis = null;
            string? analysisError = null;
            try
            {
                analysis = ArchiveReader.Analyze(fi.FullName, analyzeDimensions: true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to analyze comic file {File}", fi.FullName);
                analysisError = ex.Message;
            }

            var pages = analysis?.Pages ?? new List<PageDto>();
            var media = new MediaDto
            {
                Status = analysisError is not null ? "ERROR" : pages.Count > 0 ? "READY" : "ERROR",
                MediaType = analysis?.MediaType ?? ArchiveReader.GetArchiveMediaType(fi.FullName),
                PagesCount = pages.Count,
                Comment = analysisError ?? (pages.Count == 0 ? "No image pages found" : string.Empty),
                MediaProfile = "DIVINA",
            };

            var ci = analysis?.ComicInfo;
            if (ci is not null) parsedBookInfos.Add(ci);

            var prevMeta = prevBook?.Metadata;
            var bookMeta = new BookMetadataDto
            {
                Title = prevMeta?.TitleLock == true ? prevMeta.Title : (ci?.Title ?? baseName),
                TitleLock = prevMeta?.TitleLock ?? false,
                Summary = prevMeta?.SummaryLock == true ? prevMeta.Summary : (ci?.Summary ?? string.Empty),
                SummaryLock = prevMeta?.SummaryLock ?? false,
                Number = prevMeta?.NumberLock == true ? prevMeta.Number : (ci?.Number ?? (i + 1).ToString()),
                NumberLock = prevMeta?.NumberLock ?? false,
                NumberSort = prevMeta?.NumberSortLock == true ? prevMeta.NumberSort : (ci?.NumberSort ?? (i + 1)),
                NumberSortLock = prevMeta?.NumberSortLock ?? false,
                ReleaseDate = prevMeta?.ReleaseDateLock == true ? prevMeta.ReleaseDate : ci?.ReleaseDate,
                ReleaseDateLock = prevMeta?.ReleaseDateLock ?? false,
                Authors = prevMeta?.AuthorsLock == true ? prevMeta.Authors : (ci?.Authors ?? new List<AuthorDto>()),
                AuthorsLock = prevMeta?.AuthorsLock ?? false,
                Tags = prevMeta?.TagsLock == true ? prevMeta.Tags : (ci?.Tags ?? new List<string>()),
                TagsLock = prevMeta?.TagsLock ?? false,
                Isbn = prevMeta?.Isbn ?? string.Empty,
                IsbnLock = prevMeta?.IsbnLock ?? false,
                Links = prevMeta?.LinksLock == true ? prevMeta.Links : (ci?.Links ?? new List<WebLinkDto>()),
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
                Pages = pages,
                Metadata = bookMeta,
            };

            _db.UpsertBook(bookRow);

            if (pages.Count > 0)
            {
                EnsureBookThumbnail(bookId, fi.FullName, pages[0].FileName, thumbHeight);
            }

            _sse.Publish(prevBook is null ? "BookAdded" : "BookChanged", new
            {
                bookId,
                seriesId,
                libraryId,
            });
        }

        if (maxFileMtime == DateTime.MinValue) maxFileMtime = now;

        var firstCi = parsedBookInfos.FirstOrDefault();
        var prevSeriesMeta = prevSeries?.Metadata;
        var title = prevSeriesMeta?.TitleLock == true
            ? prevSeriesMeta.Title
            : (firstCi?.Series ?? seriesName);

        var seriesMeta = new SeriesMetadataDto
        {
            Status = prevSeriesMeta?.StatusLock == true ? prevSeriesMeta.Status : "ONGOING",
            StatusLock = prevSeriesMeta?.StatusLock ?? false,
            Title = title,
            TitleLock = prevSeriesMeta?.TitleLock ?? false,
            TitleSort = prevSeriesMeta?.TitleSortLock == true ? prevSeriesMeta.TitleSort : title,
            TitleSortLock = prevSeriesMeta?.TitleSortLock ?? false,
            Summary = prevSeriesMeta?.SummaryLock == true ? prevSeriesMeta.Summary : (oneshot ? (firstCi?.Summary ?? string.Empty) : (prevSeriesMeta?.Summary ?? string.Empty)),
            SummaryLock = prevSeriesMeta?.SummaryLock ?? false,
            ReadingDirection = prevSeriesMeta?.ReadingDirectionLock == true ? prevSeriesMeta.ReadingDirection : (prevSeriesMeta?.ReadingDirection ?? string.Empty),
            ReadingDirectionLock = prevSeriesMeta?.ReadingDirectionLock ?? false,
            Publisher = prevSeriesMeta?.PublisherLock == true ? prevSeriesMeta.Publisher : (firstCi?.Publisher ?? prevSeriesMeta?.Publisher ?? string.Empty),
            PublisherLock = prevSeriesMeta?.PublisherLock ?? false,
            AgeRating = prevSeriesMeta?.AgeRatingLock == true ? prevSeriesMeta.AgeRating : (firstCi?.AgeRating ?? prevSeriesMeta?.AgeRating),
            AgeRatingLock = prevSeriesMeta?.AgeRatingLock ?? false,
            Language = prevSeriesMeta?.LanguageLock == true ? prevSeriesMeta.Language : (firstCi?.LanguageIso ?? prevSeriesMeta?.Language ?? string.Empty),
            LanguageLock = prevSeriesMeta?.LanguageLock ?? false,
            Genres = prevSeriesMeta?.GenresLock == true
                ? prevSeriesMeta.Genres
                : parsedBookInfos.SelectMany(x => x.Genres).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            GenresLock = prevSeriesMeta?.GenresLock ?? false,
            Tags = prevSeriesMeta?.TagsLock == true
                ? prevSeriesMeta.Tags
                : parsedBookInfos.SelectMany(x => x.Tags).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            TagsLock = prevSeriesMeta?.TagsLock ?? false,
            TotalBookCount = prevSeriesMeta?.TotalBookCountLock == true ? prevSeriesMeta.TotalBookCount : (firstCi?.Count ?? prevSeriesMeta?.TotalBookCount),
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

        var result = new KomgaSeriesRow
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

        _sse.Publish(prevSeries is null ? "SeriesAdded" : "SeriesChanged", new
        {
            seriesId,
            libraryId,
        });

        return result;
    }

    private void EnsureBookThumbnail(string bookId, string filePath, string firstPageEntry, int maxHeight)
    {
        try
        {
            var pageBytes = ArchiveReader.ReadPageBytes(filePath, firstPageEntry);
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
            _logger.LogDebug(ex, "Failed to generate thumbnail for book {BookId}", bookId);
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
