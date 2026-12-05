using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Controllers;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Jellyfin.Plugin.Komga.Web;
using MediaBrowser.Common.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using Xunit;

namespace Jellyfin.Plugin.Komga.Tests;

public class PluginCoreTests : IDisposable
{
    private readonly string _tempDir;

    public PluginCoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "komga-jf-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
        }
        catch { }
    }

    private static byte[] CreateSampleJpeg(int width, int height, SKColor color)
    {
        using var bmp = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(color);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    [Fact]
    public void NaturalSortComparer_OrdersChapterNumbersNaturally()
    {
        var list = new[] { "ch10.cbz", "ch2.cbz", "ch1.cbz", "ch20.cbz" };
        var sorted = list.OrderBy(x => x, NaturalSortComparer.Instance).ToArray();
        Assert.Equal(new[] { "ch1.cbz", "ch2.cbz", "ch10.cbz", "ch20.cbz" }, sorted);
    }

    [Fact]
    public void ArchiveReader_AnalyzesCbzAndGeneratesThumbnail()
    {
        var cbzPath = Path.Combine(_tempDir, "TestManga_01.cbz");
        var page1 = CreateSampleJpeg(800, 1200, SKColors.CornflowerBlue);
        var page2 = CreateSampleJpeg(1600, 1200, SKColors.Crimson);
        const string comicInfo = """
            <ComicInfo>
              <Title>Chapter One</Title>
              <Series>Test Manga</Series>
              <Number>1</Number>
              <Writer>Alice</Writer>
              <Genre>Action, Adventure</Genre>
              <Year>2024</Year>
              <Month>5</Month>
              <Day>10</Day>
            </ComicInfo>
            """;

        using (var fs = File.Create(cbzPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var e1 = zip.CreateEntry("01.jpg");
            using (var s = e1.Open()) s.Write(page1);

            var e2 = zip.CreateEntry("02.jpg");
            using (var s = e2.Open()) s.Write(page2);

            var eXml = zip.CreateEntry("ComicInfo.xml");
            using (var s = eXml.Open()) s.Write(Encoding.UTF8.GetBytes(comicInfo));
        }

        var result = ArchiveReader.Analyze(cbzPath, analyzeDimensions: true);
        Assert.Equal(2, result.Pages.Count);
        Assert.Equal("01.jpg", result.Pages[0].FileName);
        Assert.Equal(800, result.Pages[0].Width);
        Assert.Equal(1200, result.Pages[0].Height);
        Assert.Equal(1600, result.Pages[1].Width);

        Assert.NotNull(result.ComicInfo);
        Assert.Equal("Chapter One", result.ComicInfo!.Title);
        Assert.Equal("Test Manga", result.ComicInfo.Series);
        Assert.Equal(1f, result.ComicInfo.NumberSort);
        Assert.Contains("Action", result.ComicInfo.Genres);

        var extracted = ArchiveReader.ReadPageBytes(cbzPath, "01.jpg");
        Assert.NotNull(extracted);
        var thumb = ArchiveReader.GenerateThumbnail(extracted!, 400);
        Assert.NotNull(thumb);
        Assert.Equal(400, thumb!.Value.Height);
        Assert.True(thumb.Value.JpegBytes.Length > 0);
    }

    [Fact]
    public void KomgaDb_PersistsLibrariesSeriesBooksProgressCollectionsAndReadLists()
    {
        var db = new KomgaDb(Path.Combine(_tempDir, "data"));
        db.SyncLibraries(new List<(string, string, List<string>)>
        {
            ("lib1", "Comics", new List<string> { _tempDir })
        });

        var libs = db.GetLibraries();
        Assert.Single(libs);
        Assert.Equal("Comics", libs[0].Dto.Name);

        var now = DateTime.UtcNow;
        var series = new KomgaSeriesRow
        {
            Id = "ser1",
            LibraryId = "lib1",
            Name = "One Piece",
            Url = Path.Combine(_tempDir, "One Piece"),
            Oneshot = false,
            Deleted = false,
            Created = now,
            LastModified = now,
            FileLastModified = now,
            Metadata = new SeriesMetadataDto { Title = "One Piece", TitleSort = "One Piece", Created = now, LastModified = now }
        };
        db.UpsertSeries(series);

        var book = new KomgaBookRow
        {
            Id = "book1",
            SeriesId = "ser1",
            LibraryId = "lib1",
            Name = "Vol 01",
            Url = Path.Combine(_tempDir, "One Piece", "Vol 01.cbz"),
            Number = 1,
            Oneshot = false,
            Deleted = false,
            SizeBytes = 1024,
            FileHash = "",
            Created = now,
            LastModified = now,
            FileLastModified = now,
            Media = new MediaDto { PagesCount = 10, Status = "READY", MediaProfile = "DIVINA" },
            Pages = Enumerable.Range(1, 10).Select(i => new PageDto { Number = i, FileName = $"{i}.jpg" }).ToList(),
            Metadata = new BookMetadataDto { Title = "Vol 01", Number = "1", NumberSort = 1, Created = now, LastModified = now }
        };
        db.UpsertBook(book);

        var rp = db.UpsertReadProgress("book1", "user1", 5, false);
        Assert.Equal(5, rp.Page);
        Assert.False(rp.Completed);

        var col = db.CreateCollection(new CollectionCreationDto
        {
            Name = "Favorites",
            Ordered = true,
            SeriesIds = new List<string> { "ser1" }
        });
        Assert.Single(col.SeriesIds);
        Assert.Equal("Favorites", db.GetCollectionById(col.Id)?.Name);

        var rl = db.CreateReadList(new ReadListCreationDto
        {
            Name = "Weekend Reading",
            Summary = "Must read",
            Ordered = true,
            BookIds = new List<string> { "book1" }
        });
        Assert.Single(rl.BookIds);
        Assert.Equal("Weekend Reading", db.GetReadListById(rl.Id)?.Name);

        var thumbBytes = CreateSampleJpeg(200, 300, SKColors.DarkOrange);
        var t1 = db.SaveThumbnail("BOOK", "book1", "GENERATED", true, "image/jpeg", 200, 300, thumbBytes, "gen_book1");
        var t2 = db.SaveThumbnail("BOOK", "book1", "USER_UPLOADED", false, "image/jpeg", 200, 300, thumbBytes);
        Assert.Equal(2, db.GetThumbnails("BOOK", "book1").Count);
        Assert.Equal(t1.Id, db.GetSelectedThumbnail("BOOK", "book1")?.Id);

        Assert.True(db.SelectThumbnail("BOOK", "book1", t2.Id));
        Assert.Equal(t2.Id, db.GetSelectedThumbnail("BOOK", "book1")?.Id);
        Assert.True(db.DeleteThumbnail("BOOK", "book1", t2.Id));
        Assert.Single(db.GetThumbnails("BOOK", "book1"));
    }

    [Fact]
    public void ComicInfoParser_ParsesAgeRatingsAndAuthors()
    {
        const string xml = """
            <ComicInfo>
              <Title>Special</Title>
              <AgeRating>Mature 17+</AgeRating>
              <Writer>Writer A, Writer B</Writer>
              <Penciller>Artist C</Penciller>
              <Web>https://example.com/comic</Web>
            </ComicInfo>
            """;
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var meta = ComicInfoParser.Parse(ms);
        Assert.NotNull(meta);
        Assert.Equal(18, meta!.AgeRating);
        Assert.Equal(3, meta.Authors.Count);
        Assert.Single(meta.Links);
    }

    [Fact]
    public void KomgaQueryService_AggregatesSeriesCountsAndSortsBooks()
    {
        var now = DateTime.UtcNow;
        var sr = new KomgaSeriesRow
        {
            Id = "s1",
            LibraryId = "l1",
            Name = "Series",
            Url = "/comics/Series",
            Oneshot = false,
            Deleted = false,
            Created = now,
            LastModified = now,
            FileLastModified = now,
            Metadata = new SeriesMetadataDto { Title = "Series", TitleSort = "Series", Created = now, LastModified = now }
        };
        var b1 = new KomgaBookRow
        {
            Id = "b1",
            SeriesId = "s1",
            LibraryId = "l1",
            Name = "Ch 1",
            Url = "/comics/Series/1.cbz",
            Number = 1,
            Oneshot = false,
            Deleted = false,
            SizeBytes = 100,
            FileHash = "",
            Created = now,
            LastModified = now,
            FileLastModified = now,
            Media = new MediaDto { PagesCount = 20, Status = "READY", MediaProfile = "DIVINA" },
            Pages = new List<PageDto>(),
            Metadata = new BookMetadataDto { Title = "Ch 1", Number = "1", NumberSort = 1, Created = now, LastModified = now }
        };
        var b2 = new KomgaBookRow
        {
            Id = "b2",
            SeriesId = "s1",
            LibraryId = "l1",
            Name = "Ch 2",
            Url = "/comics/Series/2.cbz",
            Number = 2,
            Oneshot = false,
            Deleted = false,
            SizeBytes = 200,
            FileHash = "",
            Created = now,
            LastModified = now,
            FileLastModified = now,
            Media = new MediaDto { PagesCount = 20, Status = "READY", MediaProfile = "DIVINA" },
            Pages = new List<PageDto>(),
            Metadata = new BookMetadataDto { Title = "Ch 2", Number = "2", NumberSort = 2, Created = now, LastModified = now }
        };

        var progress = new Dictionary<string, ReadProgressDto>
        {
            ["b1"] = new ReadProgressDto { Page = 20, Completed = true, ReadDate = now, Created = now, LastModified = now },
            ["b2"] = new ReadProgressDto { Page = 5, Completed = false, ReadDate = now, Created = now, LastModified = now },
        };

        var dto = KomgaQueryService.BuildSeriesDto(sr, new List<KomgaBookRow> { b1, b2 }, progress);
        Assert.Equal(2, dto.BooksCount);
        Assert.Equal(1, dto.BooksReadCount);
        Assert.Equal(1, dto.BooksInProgressCount);
        Assert.Equal(0, dto.BooksUnreadCount);

        var sortedDesc = KomgaQueryService.SortBooks(
            new List<BookDto> { KomgaQueryService.BuildBookDto(b1, sr, null), KomgaQueryService.BuildBookDto(b2, sr, null) },
            new[] { "metadata.numberSort,desc" });
        Assert.Equal("b2", sortedDesc[0].Id);
    }

    private static void WriteSampleCbz(string path, string title)
    {
        var page1 = CreateSampleJpeg(400, 600, SKColors.SteelBlue);
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        var e1 = zip.CreateEntry("01.jpg");
        using (var s = e1.Open()) s.Write(page1);
        var eXml = zip.CreateEntry("ComicInfo.xml");
        using (var s = eXml.Open()) s.Write(Encoding.UTF8.GetBytes($"<ComicInfo><Title>{title}</Title></ComicInfo>"));
    }

    [Fact]
    public async Task KomgaLibrarySyncService_ScansSeriesAndOneshotsWithoutForeignKeyError()
    {
        var db = new KomgaDb(Path.Combine(_tempDir, "scan-db"));
        var libRoot = Path.Combine(_tempDir, "BooksRoot");
        var seriesDir = Path.Combine(libRoot, "My Manga");
        Directory.CreateDirectory(seriesDir);

        WriteSampleCbz(Path.Combine(libRoot, "StandaloneOneshot.cbz"), "Oneshot Story");
        WriteSampleCbz(Path.Combine(seriesDir, "Ch01.cbz"), "Chapter 1");
        WriteSampleCbz(Path.Combine(seriesDir, "Ch02.cbz"), "Chapter 2");

        const string libId = "lib-books-1";
        db.SyncLibraries(new List<(string, string, List<string>)>
        {
            (libId, "Books", new List<string> { libRoot })
        });

        var syncService = new KomgaLibrarySyncService(
            libraryManager: null!,
            db: db,
            sse: new KomgaSseService(),
            logger: NullLogger<KomgaLibrarySyncService>.Instance);

        await syncService.ScanSingleLibraryInternalAsync(libId, "Books", new List<string> { libRoot }, scanDepth: 1, forceAnalyze: true, CancellationToken.None);

        var counts = db.GetCounts();
        Assert.Equal(1, counts.Libraries);
        Assert.Equal(2, counts.Series);
        Assert.Equal(3, counts.Books);

        var books = db.GetAllBookRows(new[] { libId });
        Assert.All(books, b => Assert.Equal("READY", b.Media.Status));

        // Filename (without extension) is used directly as book title
        var ch01 = Assert.Single(books, b => b.Name == "Ch01");
        var ch02 = Assert.Single(books, b => b.Name == "Ch02");
        var oneshot = Assert.Single(books, b => b.Name == "StandaloneOneshot");
        Assert.Equal("Ch01", ch01.Metadata.Title);
        Assert.Equal("Ch02", ch02.Metadata.Title);
        Assert.Equal("StandaloneOneshot", oneshot.Metadata.Title);

        // Only the 1st book of each series gets a generated poster during scan; 2nd book shares it
        Assert.Single(db.GetThumbnails("BOOK", ch01.Id));
        Assert.Single(db.GetThumbnails("BOOK", oneshot.Id));
        Assert.Empty(db.GetThumbnails("BOOK", ch02.Id));

        // Archive pages are not unpacked during scan (indexed lazily on first read)
        Assert.Empty(ch02.Pages);
    }

    [Fact]
    public void KomgaControllerBase_SerializesCamelCaseAndPreservesDictionaryKeys()
    {
        var userJson = JsonSerializer.Serialize(
            new UserDto { Id = "u1", Email = "alice", Roles = new List<string> { "USER", "ADMIN" } },
            KomgaControllerBase.CamelCaseJsonOptions);
        using (var doc = JsonDocument.Parse(userJson))
        {
            Assert.Equal("u1", doc.RootElement.GetProperty("id").GetString());
            Assert.Equal("alice", doc.RootElement.GetProperty("email").GetString());
            Assert.Equal(2, doc.RootElement.GetProperty("roles").GetArrayLength());
            Assert.False(doc.RootElement.TryGetProperty("Id", out _));
        }

        var claimJson = JsonSerializer.Serialize(
            new ClaimStatusDto { IsClaimed = true },
            KomgaControllerBase.CamelCaseJsonOptions);
        Assert.Contains("\"isClaimed\":true", claimJson);

        var settingsJson = JsonSerializer.Serialize(
            new Dictionary<string, ClientSettingDto>
            {
                ["webui.theme"] = new ClientSettingDto { Value = "dark", AllowUnauthorized = true }
            },
            KomgaControllerBase.CamelCaseJsonOptions);
        using (var doc = JsonDocument.Parse(settingsJson))
        {
            var entry = doc.RootElement.GetProperty("webui.theme");
            Assert.Equal("dark", entry.GetProperty("value").GetString());
            Assert.True(entry.GetProperty("allowUnauthorized").GetBoolean());
        }
    }

    [Fact]
    public async Task KomgaMiddleware_ServesEmbeddedUiAndResolvesEveryIndexAsset()
    {
        var appPaths = new StubApplicationPaths(_tempDir);
        var mw = new KomgaMiddleware(_ => Task.CompletedTask, appPaths, NullLogger<KomgaMiddleware>.Instance);

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = HttpMethods.Get;
        ctx.Request.Path = "/komga/";
        using var body = new MemoryStream();
        ctx.Response.Body = body;

        await mw.InvokeAsync(ctx);

        Assert.Equal(StatusCodes.Status200OK, ctx.Response.StatusCode);
        var html = Encoding.UTF8.GetString(body.ToArray());
        Assert.Contains("window.resourceBaseUrl = '/komga/';", html);

        var matches = Regex.Matches(html, @"(?:href|src)=""/komga/([^""]+)""");
        Assert.NotEmpty(matches);
        foreach (Match m in matches)
        {
            var subPath = m.Groups[1].Value;
            var resolved = mw.ResolveResourceName(subPath);
            Assert.False(string.IsNullOrEmpty(resolved), $"Embedded asset missing for /komga/{subPath}");
        }
    }

    [Fact]
    public async Task KomgaMiddleware_InjectsScriptIntoJellyfinWebIndexAndShortCircuitsPackageLookup()
    {
        var webDir = Path.Combine(_tempDir, "jellyfin-web");
        Directory.CreateDirectory(webDir);
        File.WriteAllText(
            Path.Combine(webDir, "index.html"),
            "<!DOCTYPE html><html><head><title>Jellyfin</title></head><body><div id=\"reactRoot\"></div></body></html>");

        var nextCalled = false;
        var appPaths = new StubApplicationPaths(webDir);
        var mw = new KomgaMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, appPaths, NullLogger<KomgaMiddleware>.Instance);

        // 1. /web/ returns index.html with komga-jf-inject.js injected
        var webCtx = new DefaultHttpContext();
        webCtx.Request.Method = HttpMethods.Get;
        webCtx.Request.Path = "/web/";
        using var webBody = new MemoryStream();
        webCtx.Response.Body = webBody;

        await mw.InvokeAsync(webCtx);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, webCtx.Response.StatusCode);
        var webHtml = Encoding.UTF8.GetString(webBody.ToArray());
        Assert.Contains("<script src=\"/komga/komga-jf-inject.js\" defer></script></body>", webHtml);

        // 2. /Packages/Komga short-circuits with 200 OK valid PackageInfo JSON
        var pkgCtx = new DefaultHttpContext();
        pkgCtx.Request.Method = HttpMethods.Get;
        pkgCtx.Request.Path = "/Packages/Komga";
        pkgCtx.Request.QueryString = new QueryString("?assemblyGuid=8f4a7e3b-5c2d-4e9a-9f1b-6d2c3a4e5f01");
        using var pkgBody = new MemoryStream();
        pkgCtx.Response.Body = pkgBody;

        await mw.InvokeAsync(pkgCtx);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, pkgCtx.Response.StatusCode);
        using var pkgDoc = JsonDocument.Parse(pkgBody.ToArray());
        Assert.Equal("Komga", pkgDoc.RootElement.GetProperty("name").GetString());
        Assert.Equal("8f4a7e3b-5c2d-4e9a-9f1b-6d2c3a4e5f01", pkgDoc.RootElement.GetProperty("guid").GetString());
        Assert.Equal("1.0.0.0", pkgDoc.RootElement.GetProperty("versions")[0].GetProperty("VersionNumber").GetString());
    }

    [Fact]
    public void TachiyomiCompatibility_ParsesBasicAuthApiKeyLuceneAndConvertsImages()
    {
        var basic = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("su:p@ss:word"));
        Assert.True(KomgaAuthService.TryParseBasicAuth(basic, out var user, out var pass));
        Assert.Equal("su", user);
        Assert.Equal("p@ss:word", pass);

        var emptyPass = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("su:"));
        Assert.True(KomgaAuthService.TryParseBasicAuth(emptyPass, out var u2, out var p2));
        Assert.Equal("su", u2);
        Assert.Equal("", p2);

        Assert.False(KomgaAuthService.TryParseBasicAuth("MediaBrowser Token=\"abc\"", out _, out _));

        var ctx = new DefaultHttpContext();
        ctx.Request.Headers["X-API-Key"] = "jf-api-key-123";
        var tokens = KomgaAuthService.ExtractCandidateTokens(ctx).ToList();
        Assert.Contains("jf-api-key-123", tokens);

        Assert.Equal("Re:Zero - Starting Life [ZH]", KomgaQueryService.UnescapeLuceneSearch(@"Re\:Zero \- Starting Life \[ZH\]"));

        var jpg = CreateSampleJpeg(100, 120, SKColors.MediumPurple);
        var png = ArchiveReader.ConvertImage(jpg, "png");
        Assert.NotNull(png);
        Assert.Equal("image/png", png!.Value.MediaType);
        Assert.True(png.Value.Bytes.Length > 8);
        Assert.Equal(0x89, png.Value.Bytes[0]);
        Assert.Equal((byte)'P', png.Value.Bytes[1]);
    }

    [Fact]
    public async Task LibraryManagement_SupportsCrudReorderFilesystemAndLevel2FolderScan()
    {
        var db = new KomgaDb(Path.Combine(_tempDir, "lib-crud-db"));

        // Default plugin config: do NOT auto-add Jellyfin Books libraries; entry placed on right nav
        var cfg = new Jellyfin.Plugin.Komga.Configuration.PluginConfiguration();
        Assert.False(cfg.AutoSyncJellyfinBooks);
        Assert.Equal("right", cfg.EntryPlacement);

        // Build Level-1 + Level-2 directory tree:
        // Root / CatA / SeriesX / Vol1 / 01.cbz
        // Root / CatB / SeriesY / 02.cbz
        var rootDir = Path.Combine(_tempDir, "MangaStore");
        var seriesXVol1 = Path.Combine(rootDir, "CatA", "SeriesX", "Vol1");
        var seriesYDir = Path.Combine(rootDir, "CatB", "SeriesY");
        Directory.CreateDirectory(seriesXVol1);
        Directory.CreateDirectory(seriesYDir);
        WriteSampleCbz(Path.Combine(seriesXVol1, "Ep01.cbz"), "Ep 1");
        WriteSampleCbz(Path.Combine(seriesYDir, "Ep02.cbz"), "Ep 2");

        // Verify FilesystemController browses root -> Level 1 -> Level 2 cleanly
        var level1Listing = FilesystemController.ListPath(rootDir, showFiles: false);
        Assert.Equal(new[] { "CatA", "CatB" }, level1Listing.Directories.Select(d => d.Name).ToArray());
        var level2Listing = FilesystemController.ListPath(Path.Combine(rootDir, "CatA"), showFiles: false);
        Assert.Equal(new[] { "SeriesX" }, level2Listing.Directories.Select(d => d.Name).ToArray());

        // Create two categories/libraries with PosterMode and ReadingMode
        var lib1 = db.CreateLibrary("国漫", new List<string> { rootDir }, scanDepth: 2, posterMode: "OWN_FIRST_PAGE", readingMode: "WEBTOON");
        var lib2 = db.CreateLibrary("日漫", new List<string> { Path.Combine(rootDir, "CatA") }, scanDepth: 1, posterMode: "FIRST_BOOK", readingMode: "RTL");
        Assert.Equal(2, lib1.ScanDepth);
        Assert.Equal("OWN_FIRST_PAGE", lib1.PosterMode);
        Assert.Equal("WEBTOON", lib1.ReadingMode);
        Assert.Equal(1, lib2.ScanDepth);
        Assert.Equal("FIRST_BOOK", lib2.PosterMode);
        Assert.Equal("RTL", lib2.ReadingMode);

        // Reorder libraries (日漫 first, 国漫 second)
        db.ReorderLibraries(new[] { lib2.Id, lib1.Id });
        var orderedNames = db.GetLibraries().Select(l => l.Dto.Name).ToArray();
        Assert.Equal(new[] { "日漫", "国漫" }, orderedNames);

        // Scan lib1 with Level-2 rule: should find SeriesX & SeriesY (ignoring intermediate CatA/CatB wrappers)
        var syncService = new KomgaLibrarySyncService(
            libraryManager: null!,
            db: db,
            sse: new KomgaSseService(),
            logger: NullLogger<KomgaLibrarySyncService>.Instance);

        await syncService.ScanSingleLibraryInternalAsync(lib1.Id, lib1.Name, lib1.Roots, lib1.ScanDepth, forceAnalyze: true, CancellationToken.None, lib1.PosterMode);
        var lib1Series = db.GetAllSeriesRows(new[] { lib1.Id }).Select(s => s.Name).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "SeriesX", "SeriesY" }, lib1Series);

        // Update and Delete lib2
        var updated = db.UpdateLibrary(lib2.Id, "热门日漫", new List<string> { Path.Combine(rootDir, "CatA") }, scanDepth: 1, posterMode: "OWN_FIRST_PAGE", readingMode: "LTR");
        Assert.Equal("热门日漫", updated?.Name);
        Assert.Equal("OWN_FIRST_PAGE", updated?.PosterMode);
        Assert.Equal("LTR", updated?.ReadingMode);
        Assert.True(db.DeleteLibrary(lib2.Id));
        Assert.Single(db.GetLibraries());
    }

    private sealed class StubApplicationPaths : IApplicationPaths
    {
        public StubApplicationPaths(string webPath) => WebPath = webPath;

        public string ProgramDataPath => string.Empty;
        public string WebPath { get; }
        public string ProgramSystemPath => string.Empty;
        public string DataPath => string.Empty;
        public string ImageCachePath => string.Empty;
        public string PluginsPath => string.Empty;
        public string PluginConfigurationsPath => string.Empty;
        public string LogDirectoryPath => string.Empty;
        public string ConfigurationDirectoryPath => string.Empty;
        public string SystemConfigurationFilePath => string.Empty;
        public string CachePath => string.Empty;
        public string TempDirectory => string.Empty;
        public string VirtualDataPath => string.Empty;
        public string TrickplayPath => string.Empty;
        public string BackupPath => string.Empty;
        public void MakeSanityCheckOrThrow() { }
        public void CreateAndCheckMarker(string path, string markerName, bool recursive) { }
    }
}
