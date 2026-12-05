using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jellyfin.Plugin.Komga.Models;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Komga.Data;

public sealed class KomgaSeriesRow
{
    public required string Id { get; init; }
    public required string LibraryId { get; init; }
    public required string Name { get; init; }
    public required string Url { get; init; }
    public required bool Oneshot { get; init; }
    public required bool Deleted { get; init; }
    public required DateTime Created { get; init; }
    public required DateTime LastModified { get; init; }
    public required DateTime FileLastModified { get; init; }
    public required SeriesMetadataDto Metadata { get; init; }
}

public sealed class KomgaBookRow
{
    public required string Id { get; init; }
    public required string SeriesId { get; init; }
    public required string LibraryId { get; init; }
    public required string Name { get; init; }
    public required string Url { get; init; }
    public required int Number { get; init; }
    public required bool Oneshot { get; init; }
    public required bool Deleted { get; init; }
    public required long SizeBytes { get; init; }
    public required string FileHash { get; init; }
    public required DateTime Created { get; init; }
    public required DateTime LastModified { get; init; }
    public required DateTime FileLastModified { get; init; }
    public required MediaDto Media { get; init; }
    public required List<PageDto> Pages { get; init; }
    public required BookMetadataDto Metadata { get; init; }
}

public sealed class KomgaThumbnailRow
{
    public required string Id { get; init; }
    public required string OwnerType { get; init; } // BOOK, SERIES, COLLECTION, READLIST
    public required string OwnerId { get; init; }
    public required string Type { get; init; } // GENERATED, USER_UPLOADED
    public required bool Selected { get; init; }
    public required string MediaType { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required long FileSize { get; init; }
    public required string FilePath { get; init; }
}

public class KomgaDb
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _connectionString;
    private readonly object _cacheLock = new();
    private List<KomgaSeriesRow>? _allSeriesCache;
    private List<KomgaBookRow>? _allBooksCache;
    public string ThumbnailsDirectory { get; }

    public KomgaDb(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        var dbPath = Path.Combine(dataDirectory, "komga.db");
        ThumbnailsDirectory = Path.Combine(dataDirectory, "thumbnails");
        Directory.CreateDirectory(ThumbnailsDirectory);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        }.ToString();

        InitializeSchema();
    }

    private void InvalidateSeriesCache()
    {
        lock (_cacheLock)
        {
            _allSeriesCache = null;
        }
    }

    private void InvalidateBooksCache()
    {
        lock (_cacheLock)
        {
            _allBooksCache = null;
        }
    }

    private void InvalidateAllCaches()
    {
        lock (_cacheLock)
        {
            _allSeriesCache = null;
            _allBooksCache = null;
        }
    }

    public SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    public static string StableId(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes[..12]).ToLowerInvariant();
    }

    private void InitializeSchema()
    {
        using var conn = OpenConnection();
        using (var wal = conn.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            wal.ExecuteNonQuery();
        }
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS libraries (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                root TEXT NOT NULL,
                roots_json TEXT NOT NULL,
                unavailable INTEGER NOT NULL DEFAULT 0,
                scan_depth INTEGER NOT NULL DEFAULT 1,
                sort_order INTEGER NOT NULL DEFAULT 0,
                poster_mode TEXT NOT NULL DEFAULT 'FIRST_BOOK',
                reading_mode TEXT NOT NULL DEFAULT 'FOLLOW_GLOBAL'
            );

            CREATE TABLE IF NOT EXISTS series (
                id TEXT PRIMARY KEY,
                library_id TEXT NOT NULL,
                name TEXT NOT NULL,
                url TEXT NOT NULL,
                oneshot INTEGER NOT NULL DEFAULT 0,
                deleted INTEGER NOT NULL DEFAULT 0,
                created TEXT NOT NULL,
                last_modified TEXT NOT NULL,
                file_last_modified TEXT NOT NULL,
                metadata_json TEXT NOT NULL,
                FOREIGN KEY (library_id) REFERENCES libraries(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_series_library ON series(library_id);

            CREATE TABLE IF NOT EXISTS books (
                id TEXT PRIMARY KEY,
                series_id TEXT NOT NULL,
                library_id TEXT NOT NULL,
                name TEXT NOT NULL,
                url TEXT NOT NULL,
                number INTEGER NOT NULL,
                oneshot INTEGER NOT NULL DEFAULT 0,
                deleted INTEGER NOT NULL DEFAULT 0,
                size_bytes INTEGER NOT NULL,
                file_hash TEXT NOT NULL DEFAULT '',
                created TEXT NOT NULL,
                last_modified TEXT NOT NULL,
                file_last_modified TEXT NOT NULL,
                media_json TEXT NOT NULL,
                pages_json TEXT NOT NULL,
                metadata_json TEXT NOT NULL,
                FOREIGN KEY (series_id) REFERENCES series(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_books_series ON books(series_id);
            CREATE INDEX IF NOT EXISTS idx_books_library ON books(library_id);

            CREATE TABLE IF NOT EXISTS read_progress (
                book_id TEXT NOT NULL,
                user_id TEXT NOT NULL,
                page INTEGER NOT NULL,
                completed INTEGER NOT NULL,
                read_date TEXT NOT NULL,
                created TEXT NOT NULL,
                last_modified TEXT NOT NULL,
                device_id TEXT NOT NULL DEFAULT 'jellyfin-web',
                device_name TEXT NOT NULL DEFAULT 'Jellyfin Web',
                PRIMARY KEY (book_id, user_id),
                FOREIGN KEY (book_id) REFERENCES books(id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS idx_rp_user ON read_progress(user_id);

            CREATE TABLE IF NOT EXISTS collections (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                ordered INTEGER NOT NULL DEFAULT 0,
                created_date TEXT NOT NULL,
                last_modified_date TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS collection_series (
                collection_id TEXT NOT NULL,
                series_id TEXT NOT NULL,
                number INTEGER NOT NULL,
                PRIMARY KEY (collection_id, series_id),
                FOREIGN KEY (collection_id) REFERENCES collections(id) ON DELETE CASCADE,
                FOREIGN KEY (series_id) REFERENCES series(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS readlists (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                summary TEXT NOT NULL DEFAULT '',
                ordered INTEGER NOT NULL DEFAULT 1,
                created_date TEXT NOT NULL,
                last_modified_date TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS readlist_books (
                readlist_id TEXT NOT NULL,
                book_id TEXT NOT NULL,
                number INTEGER NOT NULL,
                PRIMARY KEY (readlist_id, book_id),
                FOREIGN KEY (readlist_id) REFERENCES readlists(id) ON DELETE CASCADE,
                FOREIGN KEY (book_id) REFERENCES books(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS thumbnails (
                id TEXT PRIMARY KEY,
                owner_type TEXT NOT NULL,
                owner_id TEXT NOT NULL,
                type TEXT NOT NULL,
                selected INTEGER NOT NULL DEFAULT 0,
                media_type TEXT NOT NULL,
                width INTEGER NOT NULL,
                height INTEGER NOT NULL,
                file_size INTEGER NOT NULL,
                file_path TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_thumb_owner ON thumbnails(owner_type, owner_id);

            CREATE TABLE IF NOT EXISTS client_settings (
                scope TEXT NOT NULL,
                key TEXT NOT NULL,
                value TEXT NOT NULL,
                allow_unauthorized INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (scope, key)
            );
            """;
        cmd.ExecuteNonQuery();

        EnsureLibrariesColumns(conn);
        EnsureLibraryScopedListColumns(conn);
    }

    private static void EnsureLibraryScopedListColumns(SqliteConnection conn)
    {
        foreach (var table in new[] { "collections", "readlists" })
        {
            var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = $"PRAGMA table_info({table})";
                using var reader = pragma.ExecuteReader();
                while (reader.Read()) cols.Add(reader.GetString(1));
            }

            if (!cols.Contains("library_id"))
            {
                using var alter = conn.CreateCommand();
                alter.CommandText = $"ALTER TABLE {table} ADD COLUMN library_id TEXT NOT NULL DEFAULT ''";
                alter.ExecuteNonQuery();
            }
        }
    }

    private static void EnsureLibrariesColumns(SqliteConnection conn)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA table_info(libraries)";
            using var reader = pragma.ExecuteReader();
            while (reader.Read()) cols.Add(reader.GetString(1));
        }

        if (!cols.Contains("scan_depth"))
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE libraries ADD COLUMN scan_depth INTEGER NOT NULL DEFAULT 1";
            alter.ExecuteNonQuery();
        }

        if (!cols.Contains("sort_order"))
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE libraries ADD COLUMN sort_order INTEGER NOT NULL DEFAULT 0";
            alter.ExecuteNonQuery();
        }

        if (!cols.Contains("poster_mode"))
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE libraries ADD COLUMN poster_mode TEXT NOT NULL DEFAULT 'FIRST_BOOK'";
            alter.ExecuteNonQuery();
        }

        if (!cols.Contains("reading_mode"))
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE libraries ADD COLUMN reading_mode TEXT NOT NULL DEFAULT 'FOLLOW_GLOBAL'";
            alter.ExecuteNonQuery();
        }
    }

    private static string ToIso(DateTime dt) => dt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTime FromIso(string s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : DateTime.UtcNow;

    // ─── Libraries ──────────────────────────────────────────────────────────

    public static List<string> NormalizeRoots(string? singleRoot, IEnumerable<string>? multiRoots)
    {
        var raw = new List<string>();
        if (multiRoots is not null)
        {
            raw.AddRange(multiRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()));
        }
        if (!string.IsNullOrWhiteSpace(singleRoot))
        {
            var trimmed = singleRoot.Trim();
            if (!raw.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            {
                raw.Insert(0, trimmed);
            }
        }
        return raw.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static int NormalizeScanDepth(int? depth) => depth switch
    {
        0 => 0,
        2 => 2,
        _ => 1,
    };

    public static string NormalizePosterMode(string? mode) =>
        string.Equals(mode?.Trim(), "OWN_FIRST_PAGE", StringComparison.OrdinalIgnoreCase)
            ? "OWN_FIRST_PAGE"
            : "FIRST_BOOK";

    public static string NormalizeReadingMode(string? mode) => mode?.Trim().ToUpperInvariant() switch
    {
        "WEBTOON" => "WEBTOON",
        "LTR" => "LTR",
        "RTL" => "RTL",
        "DOUBLE_LTR" => "DOUBLE_LTR",
        "DOUBLE_RTL" => "DOUBLE_RTL",
        _ => "FOLLOW_GLOBAL",
    };

    public void SyncLibraries(IReadOnlyList<(string Id, string Name, List<string> Roots)> libraries)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        foreach (var lib in libraries)
        {
            var primaryRoot = lib.Roots.FirstOrDefault() ?? string.Empty;
            var unavailable = lib.Roots.Count == 0 || lib.Roots.All(r => !Directory.Exists(r));
            using var upCmd = conn.CreateCommand();
            upCmd.Transaction = tx;
            upCmd.CommandText = """
                INSERT INTO libraries (id, name, root, roots_json, unavailable, scan_depth, sort_order, poster_mode, reading_mode)
                VALUES ($id, $name, $root, $rootsJson, $unavailable, 1, 0, 'FIRST_BOOK', 'FOLLOW_GLOBAL')
                ON CONFLICT(id) DO UPDATE SET
                    name = excluded.name,
                    root = excluded.root,
                    roots_json = excluded.roots_json,
                    unavailable = excluded.unavailable
                """;
            upCmd.Parameters.AddWithValue("$id", lib.Id);
            upCmd.Parameters.AddWithValue("$name", lib.Name);
            upCmd.Parameters.AddWithValue("$root", primaryRoot);
            upCmd.Parameters.AddWithValue("$rootsJson", JsonSerializer.Serialize(lib.Roots, JsonOptions));
            upCmd.Parameters.AddWithValue("$unavailable", unavailable ? 1 : 0);
            upCmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public LibraryDto CreateLibrary(
        string name,
        List<string> roots,
        int scanDepth = 1,
        string? customId = null,
        string? posterMode = null,
        string? readingMode = null)
    {
        var normalizedRoots = NormalizeRoots(null, roots);
        var normalizedDepth = NormalizeScanDepth(scanDepth);
        var normalizedPosterMode = NormalizePosterMode(posterMode);
        var normalizedReadingMode = NormalizeReadingMode(readingMode);
        var primaryRoot = normalizedRoots.FirstOrDefault() ?? string.Empty;
        var unavailable = normalizedRoots.Count == 0 || normalizedRoots.All(r => !Directory.Exists(r));
        var id = string.IsNullOrWhiteSpace(customId) ? Guid.NewGuid().ToString("N")[..16] : customId;

        using var conn = OpenConnection();
        int nextOrder;
        using (var ordCmd = conn.CreateCommand())
        {
            ordCmd.CommandText = "SELECT COALESCE(MAX(sort_order), -1) + 1 FROM libraries";
            nextOrder = Convert.ToInt32(ordCmd.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO libraries (id, name, root, roots_json, unavailable, scan_depth, sort_order, poster_mode, reading_mode)
            VALUES ($id, $name, $root, $rootsJson, $unavailable, $scanDepth, $sortOrder, $posterMode, $readingMode)
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$name", name.Trim());
        cmd.Parameters.AddWithValue("$root", primaryRoot);
        cmd.Parameters.AddWithValue("$rootsJson", JsonSerializer.Serialize(normalizedRoots, JsonOptions));
        cmd.Parameters.AddWithValue("$unavailable", unavailable ? 1 : 0);
        cmd.Parameters.AddWithValue("$scanDepth", normalizedDepth);
        cmd.Parameters.AddWithValue("$sortOrder", nextOrder);
        cmd.Parameters.AddWithValue("$posterMode", normalizedPosterMode);
        cmd.Parameters.AddWithValue("$readingMode", normalizedReadingMode);
        cmd.ExecuteNonQuery();

        return GetLibraryById(id)!.Value.Dto;
    }

    public LibraryDto? UpdateLibrary(
        string id,
        string? name,
        List<string>? roots,
        int? scanDepth,
        string? posterMode = null,
        string? readingMode = null)
    {
        var existing = GetLibraryById(id);
        if (existing is null) return null;

        var newName = string.IsNullOrWhiteSpace(name) ? existing.Value.Dto.Name : name.Trim();
        var newRoots = roots is not null ? NormalizeRoots(null, roots) : existing.Value.Roots;
        var newDepth = scanDepth.HasValue ? NormalizeScanDepth(scanDepth) : existing.Value.Dto.ScanDepth;
        var newPosterMode = posterMode is not null ? NormalizePosterMode(posterMode) : existing.Value.Dto.PosterMode;
        var newReadingMode = readingMode is not null ? NormalizeReadingMode(readingMode) : existing.Value.Dto.ReadingMode;
        var primaryRoot = newRoots.FirstOrDefault() ?? string.Empty;
        var unavailable = newRoots.Count == 0 || newRoots.All(r => !Directory.Exists(r));

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE libraries
            SET name = $name,
                root = $root,
                roots_json = $rootsJson,
                unavailable = $unavailable,
                scan_depth = $scanDepth,
                poster_mode = $posterMode,
                reading_mode = $readingMode
            WHERE id = $id
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$name", newName);
        cmd.Parameters.AddWithValue("$root", primaryRoot);
        cmd.Parameters.AddWithValue("$rootsJson", JsonSerializer.Serialize(newRoots, JsonOptions));
        cmd.Parameters.AddWithValue("$unavailable", unavailable ? 1 : 0);
        cmd.Parameters.AddWithValue("$scanDepth", newDepth);
        cmd.Parameters.AddWithValue("$posterMode", newPosterMode);
        cmd.Parameters.AddWithValue("$readingMode", newReadingMode);
        cmd.ExecuteNonQuery();

        return GetLibraryById(id)?.Dto;
    }

    public void ClearGeneratedBookThumbnailsForLibrary(string libraryId)
    {
        using var conn = OpenConnection();
        var thumbIds = new List<string>();
        var filesToDelete = new List<string>();

        using (var q = conn.CreateCommand())
        {
            q.CommandText = """
                SELECT t.id, t.file_path
                FROM thumbnails t
                INNER JOIN books b ON t.owner_id = b.id
                WHERE t.owner_type = 'BOOK' AND t.type = 'GENERATED' AND b.library_id = $libId
                """;
            q.Parameters.AddWithValue("$libId", libraryId);
            using var reader = q.ExecuteReader();
            while (reader.Read())
            {
                thumbIds.Add(reader.GetString(0));
                filesToDelete.Add(reader.GetString(1));
            }
        }

        if (thumbIds.Count > 0)
        {
            using var delCmd = conn.CreateCommand();
            var tp = string.Join(",", thumbIds.Select((_, idx) => $"$t{idx}"));
            delCmd.CommandText = $"DELETE FROM thumbnails WHERE id IN ({tp})";
            for (var i = 0; i < thumbIds.Count; i++) delCmd.Parameters.AddWithValue($"$t{i}", thumbIds[i]);
            delCmd.ExecuteNonQuery();
        }

        foreach (var f in filesToDelete)
        {
            try
            {
                if (File.Exists(f)) File.Delete(f);
            }
            catch
            {
            }
        }
    }

    public bool DeleteLibrary(string id)
    {
        using var conn = OpenConnection();
        var thumbFilesToDelete = new List<string>();
        var ownerIds = new List<string>();

        using (var q = conn.CreateCommand())
        {
            q.CommandText = """
                SELECT id FROM series WHERE library_id = $libId
                UNION ALL
                SELECT id FROM books WHERE library_id = $libId
                """;
            q.Parameters.AddWithValue("$libId", id);
            using var reader = q.ExecuteReader();
            while (reader.Read()) ownerIds.Add(reader.GetString(0));
        }

        if (ownerIds.Count > 0)
        {
            using var tCmd = conn.CreateCommand();
            var placeholders = string.Join(",", ownerIds.Select((_, idx) => $"$o{idx}"));
            tCmd.CommandText = $"SELECT id, file_path FROM thumbnails WHERE owner_id IN ({placeholders})";
            for (var i = 0; i < ownerIds.Count; i++) tCmd.Parameters.AddWithValue($"$o{i}", ownerIds[i]);
            var thumbIds = new List<string>();
            using (var r = tCmd.ExecuteReader())
            {
                while (r.Read())
                {
                    thumbIds.Add(r.GetString(0));
                    thumbFilesToDelete.Add(r.GetString(1));
                }
            }

            if (thumbIds.Count > 0)
            {
                using var dtCmd = conn.CreateCommand();
                var tp = string.Join(",", thumbIds.Select((_, idx) => $"$t{idx}"));
                dtCmd.CommandText = $"DELETE FROM thumbnails WHERE id IN ({tp})";
                for (var i = 0; i < thumbIds.Count; i++) dtCmd.Parameters.AddWithValue($"$t{i}", thumbIds[i]);
                dtCmd.ExecuteNonQuery();
            }
        }

        using var delCmd = conn.CreateCommand();
        delCmd.CommandText = "DELETE FROM libraries WHERE id = $id";
        delCmd.Parameters.AddWithValue("$id", id);
        var affected = delCmd.ExecuteNonQuery();

        foreach (var f in thumbFilesToDelete)
        {
            try
            {
                if (File.Exists(f)) File.Delete(f);
            }
            catch
            {
            }
        }

        if (affected > 0)
        {
            InvalidateAllCaches();
        }

        return affected > 0;
    }

    public void ReorderLibraries(IReadOnlyList<string> orderedIds)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        for (var i = 0; i < orderedIds.Count; i++)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE libraries SET sort_order = $order WHERE id = $id";
            cmd.Parameters.AddWithValue("$order", i);
            cmd.Parameters.AddWithValue("$id", orderedIds[i]);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public List<(LibraryDto Dto, List<string> Roots)> GetLibraries()
    {
        var result = new List<(LibraryDto, List<string>)>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, root, roots_json, unavailable, scan_depth, poster_mode, reading_mode FROM libraries ORDER BY sort_order ASC, name COLLATE NOCASE ASC";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var roots = JsonSerializer.Deserialize<List<string>>(reader.GetString(3), JsonOptions) ?? new List<string>();
            var primaryRoot = reader.GetString(2);
            if (roots.Count == 0 && !string.IsNullOrWhiteSpace(primaryRoot)) roots.Add(primaryRoot);
            var unavailable = roots.Count == 0 || roots.All(r => !Directory.Exists(r));
            var dto = new LibraryDto
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Root = primaryRoot,
                Roots = roots,
                ScanDepth = reader.GetInt32(5),
                PosterMode = reader.IsDBNull(6) ? "FIRST_BOOK" : NormalizePosterMode(reader.GetString(6)),
                ReadingMode = reader.IsDBNull(7) ? "FOLLOW_GLOBAL" : NormalizeReadingMode(reader.GetString(7)),
                Unavailable = unavailable,
            };
            result.Add((dto, roots));
        }

        return result;
    }

    public (LibraryDto Dto, List<string> Roots)? GetLibraryById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, root, roots_json, unavailable, scan_depth, poster_mode, reading_mode FROM libraries WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        var roots = JsonSerializer.Deserialize<List<string>>(reader.GetString(3), JsonOptions) ?? new List<string>();
        var primaryRoot = reader.GetString(2);
        if (roots.Count == 0 && !string.IsNullOrWhiteSpace(primaryRoot)) roots.Add(primaryRoot);
        var unavailable = roots.Count == 0 || roots.All(r => !Directory.Exists(r));
        var dto = new LibraryDto
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Root = primaryRoot,
            Roots = roots,
            ScanDepth = reader.GetInt32(5),
            PosterMode = reader.IsDBNull(6) ? "FIRST_BOOK" : NormalizePosterMode(reader.GetString(6)),
            ReadingMode = reader.IsDBNull(7) ? "FOLLOW_GLOBAL" : NormalizeReadingMode(reader.GetString(7)),
            Unavailable = unavailable,
        };
        return (dto, roots);
    }

    // ─── Series ─────────────────────────────────────────────────────────────

    public KomgaSeriesRow? GetSeriesRow(string seriesId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, library_id, name, url, oneshot, deleted, created, last_modified, file_last_modified, metadata_json
            FROM series WHERE id = $id
            """;
        cmd.Parameters.AddWithValue("$id", seriesId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadSeriesRow(reader) : null;
    }

    public List<KomgaSeriesRow> GetAllSeriesRows(IEnumerable<string>? allowedLibraryIds = null)
    {
        List<KomgaSeriesRow> snapshot;
        lock (_cacheLock)
        {
            if (_allSeriesCache is null)
            {
                var loaded = new List<KomgaSeriesRow>();
                using var conn = OpenConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT id, library_id, name, url, oneshot, deleted, created, last_modified, file_last_modified, metadata_json
                    FROM series
                    """;
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    loaded.Add(ReadSeriesRow(reader));
                }
                _allSeriesCache = loaded;
            }
            snapshot = _allSeriesCache;
        }

        if (allowedLibraryIds is null)
        {
            return new List<KomgaSeriesRow>(snapshot);
        }

        var allowedSet = allowedLibraryIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return snapshot.Where(row => allowedSet.Contains(row.LibraryId)).ToList();
    }

    public void UpsertSeries(KomgaSeriesRow row)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO series (id, library_id, name, url, oneshot, deleted, created, last_modified, file_last_modified, metadata_json)
            VALUES ($id, $library_id, $name, $url, $oneshot, $deleted, $created, $last_modified, $file_last_modified, $metadata_json)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                url = excluded.url,
                oneshot = excluded.oneshot,
                deleted = excluded.deleted,
                last_modified = excluded.last_modified,
                file_last_modified = excluded.file_last_modified,
                metadata_json = excluded.metadata_json
            """;
        cmd.Parameters.AddWithValue("$id", row.Id);
        cmd.Parameters.AddWithValue("$library_id", row.LibraryId);
        cmd.Parameters.AddWithValue("$name", row.Name);
        cmd.Parameters.AddWithValue("$url", row.Url);
        cmd.Parameters.AddWithValue("$oneshot", row.Oneshot ? 1 : 0);
        cmd.Parameters.AddWithValue("$deleted", row.Deleted ? 1 : 0);
        cmd.Parameters.AddWithValue("$created", ToIso(row.Created));
        cmd.Parameters.AddWithValue("$last_modified", ToIso(row.LastModified));
        cmd.Parameters.AddWithValue("$file_last_modified", ToIso(row.FileLastModified));
        cmd.Parameters.AddWithValue("$metadata_json", JsonSerializer.Serialize(row.Metadata, JsonOptions));
        cmd.ExecuteNonQuery();
        InvalidateSeriesCache();
    }

    public void DeleteMissingSeriesForLibrary(string libraryId, HashSet<string> activeSeriesIds)
    {
        using var conn = OpenConnection();
        var existing = new List<string>();
        using (var sel = conn.CreateCommand())
        {
            sel.CommandText = "SELECT id FROM series WHERE library_id = $lib";
            sel.Parameters.AddWithValue("$lib", libraryId);
            using var r = sel.ExecuteReader();
            while (r.Read()) existing.Add(r.GetString(0));
        }

        var deletedAny = false;
        foreach (var id in existing.Where(x => !activeSeriesIds.Contains(x)))
        {
            DeleteThumbnailsForOwner("SERIES", id);
            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM series WHERE id = $id";
            del.Parameters.AddWithValue("$id", id);
            del.ExecuteNonQuery();
            deletedAny = true;
        }
        if (deletedAny) InvalidateAllCaches();
    }

    // ─── Books ──────────────────────────────────────────────────────────────

    public KomgaBookRow? GetBookRow(string bookId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, series_id, library_id, name, url, number, oneshot, deleted, size_bytes, file_hash, created, last_modified, file_last_modified, media_json, pages_json, metadata_json
            FROM books WHERE id = $id
            """;
        cmd.Parameters.AddWithValue("$id", bookId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadBookRow(reader) : null;
    }

    public List<KomgaBookRow> GetAllBookRows(IEnumerable<string>? allowedLibraryIds = null)
    {
        List<KomgaBookRow> snapshot;
        lock (_cacheLock)
        {
            if (_allBooksCache is null)
            {
                var loaded = new List<KomgaBookRow>();
                using var conn = OpenConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT id, series_id, library_id, name, url, number, oneshot, deleted, size_bytes, file_hash, created, last_modified, file_last_modified, media_json, pages_json, metadata_json
                    FROM books
                    """;
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    loaded.Add(ReadBookRow(reader));
                }
                _allBooksCache = loaded;
            }
            snapshot = _allBooksCache;
        }

        if (allowedLibraryIds is null)
        {
            return new List<KomgaBookRow>(snapshot);
        }

        var allowedSet = allowedLibraryIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return snapshot.Where(row => allowedSet.Contains(row.LibraryId)).ToList();
    }

    public List<KomgaBookRow> GetBooksBySeries(string seriesId)
    {
        var list = new List<KomgaBookRow>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, series_id, library_id, name, url, number, oneshot, deleted, size_bytes, file_hash, created, last_modified, file_last_modified, media_json, pages_json, metadata_json
            FROM books WHERE series_id = $sid ORDER BY number ASC
            """;
        cmd.Parameters.AddWithValue("$sid", seriesId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(ReadBookRow(reader));
        return list;
    }

    public void UpsertBook(KomgaBookRow row)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO books (id, series_id, library_id, name, url, number, oneshot, deleted, size_bytes, file_hash, created, last_modified, file_last_modified, media_json, pages_json, metadata_json)
            VALUES ($id, $series_id, $library_id, $name, $url, $number, $oneshot, $deleted, $size_bytes, $file_hash, $created, $last_modified, $file_last_modified, $media_json, $pages_json, $metadata_json)
            ON CONFLICT(id) DO UPDATE SET
                series_id = excluded.series_id,
                name = excluded.name,
                url = excluded.url,
                number = excluded.number,
                oneshot = excluded.oneshot,
                deleted = excluded.deleted,
                size_bytes = excluded.size_bytes,
                file_hash = excluded.file_hash,
                last_modified = excluded.last_modified,
                file_last_modified = excluded.file_last_modified,
                media_json = excluded.media_json,
                pages_json = excluded.pages_json,
                metadata_json = excluded.metadata_json
            """;
        cmd.Parameters.AddWithValue("$id", row.Id);
        cmd.Parameters.AddWithValue("$series_id", row.SeriesId);
        cmd.Parameters.AddWithValue("$library_id", row.LibraryId);
        cmd.Parameters.AddWithValue("$name", row.Name);
        cmd.Parameters.AddWithValue("$url", row.Url);
        cmd.Parameters.AddWithValue("$number", row.Number);
        cmd.Parameters.AddWithValue("$oneshot", row.Oneshot ? 1 : 0);
        cmd.Parameters.AddWithValue("$deleted", row.Deleted ? 1 : 0);
        cmd.Parameters.AddWithValue("$size_bytes", row.SizeBytes);
        cmd.Parameters.AddWithValue("$file_hash", row.FileHash);
        cmd.Parameters.AddWithValue("$created", ToIso(row.Created));
        cmd.Parameters.AddWithValue("$last_modified", ToIso(row.LastModified));
        cmd.Parameters.AddWithValue("$file_last_modified", ToIso(row.FileLastModified));
        cmd.Parameters.AddWithValue("$media_json", JsonSerializer.Serialize(row.Media, JsonOptions));
        cmd.Parameters.AddWithValue("$pages_json", JsonSerializer.Serialize(row.Pages, JsonOptions));
        cmd.Parameters.AddWithValue("$metadata_json", JsonSerializer.Serialize(row.Metadata, JsonOptions));
        cmd.ExecuteNonQuery();
        InvalidateBooksCache();
    }

    public void DeleteMissingBooksForLibrary(string libraryId, HashSet<string> activeBookIds)
    {
        using var conn = OpenConnection();
        var existing = new List<string>();
        using (var sel = conn.CreateCommand())
        {
            sel.CommandText = "SELECT id FROM books WHERE library_id = $lib";
            sel.Parameters.AddWithValue("$lib", libraryId);
            using var r = sel.ExecuteReader();
            while (r.Read()) existing.Add(r.GetString(0));
        }

        var deletedAny = false;
        foreach (var id in existing.Where(x => !activeBookIds.Contains(x)))
        {
            DeleteThumbnailsForOwner("BOOK", id);
            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM books WHERE id = $id";
            del.Parameters.AddWithValue("$id", id);
            del.ExecuteNonQuery();
            deletedAny = true;
        }
        if (deletedAny) InvalidateBooksCache();
    }

    // ─── Read Progress ──────────────────────────────────────────────────────

    public Dictionary<string, ReadProgressDto> GetReadProgressByUser(string userId)
    {
        var dict = new Dictionary<string, ReadProgressDto>(StringComparer.OrdinalIgnoreCase);
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT book_id, page, completed, read_date, created, last_modified, device_id, device_name
            FROM read_progress WHERE user_id = $uid
            """;
        cmd.Parameters.AddWithValue("$uid", userId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            dict[reader.GetString(0)] = new ReadProgressDto
            {
                Page = reader.GetInt32(1),
                Completed = reader.GetInt32(2) != 0,
                ReadDate = FromIso(reader.GetString(3)),
                Created = FromIso(reader.GetString(4)),
                LastModified = FromIso(reader.GetString(5)),
                DeviceId = reader.GetString(6),
                DeviceName = reader.GetString(7),
            };
        }
        return dict;
    }

    public ReadProgressDto? GetReadProgress(string bookId, string userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page, completed, read_date, created, last_modified, device_id, device_name
            FROM read_progress WHERE book_id = $bid AND user_id = $uid
            """;
        cmd.Parameters.AddWithValue("$bid", bookId);
        cmd.Parameters.AddWithValue("$uid", userId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new ReadProgressDto
        {
            Page = reader.GetInt32(0),
            Completed = reader.GetInt32(1) != 0,
            ReadDate = FromIso(reader.GetString(2)),
            Created = FromIso(reader.GetString(3)),
            LastModified = FromIso(reader.GetString(4)),
            DeviceId = reader.GetString(5),
            DeviceName = reader.GetString(6),
        };
    }

    public ReadProgressDto UpsertReadProgress(string bookId, string userId, int page, bool completed)
    {
        var now = DateTime.UtcNow;
        var existing = GetReadProgress(bookId, userId);
        var created = existing?.Created ?? now;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO read_progress (book_id, user_id, page, completed, read_date, created, last_modified, device_id, device_name)
            VALUES ($bid, $uid, $page, $completed, $read_date, $created, $last_modified, 'jellyfin-web', 'Jellyfin Web')
            ON CONFLICT(book_id, user_id) DO UPDATE SET
                page = excluded.page,
                completed = excluded.completed,
                read_date = excluded.read_date,
                last_modified = excluded.last_modified
            """;
        cmd.Parameters.AddWithValue("$bid", bookId);
        cmd.Parameters.AddWithValue("$uid", userId);
        cmd.Parameters.AddWithValue("$page", page);
        cmd.Parameters.AddWithValue("$completed", completed ? 1 : 0);
        cmd.Parameters.AddWithValue("$read_date", ToIso(now));
        cmd.Parameters.AddWithValue("$created", ToIso(created));
        cmd.Parameters.AddWithValue("$last_modified", ToIso(now));
        cmd.ExecuteNonQuery();

        return new ReadProgressDto
        {
            Page = page,
            Completed = completed,
            ReadDate = now,
            Created = created,
            LastModified = now,
            DeviceId = "jellyfin-web",
            DeviceName = "Jellyfin Web",
        };
    }

    public void DeleteReadProgress(string bookId, string userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM read_progress WHERE book_id = $bid AND user_id = $uid";
        cmd.Parameters.AddWithValue("$bid", bookId);
        cmd.Parameters.AddWithValue("$uid", userId);
        cmd.ExecuteNonQuery();
    }

    // ─── Collections ────────────────────────────────────────────────────────

    public List<CollectionDto> GetCollections()
    {
        var list = new List<CollectionDto>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, ordered, created_date, last_modified_date, library_id FROM collections ORDER BY name COLLATE NOCASE";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new CollectionDto
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Ordered = reader.GetInt32(2) != 0,
                CreatedDate = FromIso(reader.GetString(3)),
                LastModifiedDate = FromIso(reader.GetString(4)),
                LibraryId = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                SeriesIds = new List<string>(),
                Filtered = false,
            });
        }

        foreach (var col in list)
        {
            col.SeriesIds = GetCollectionSeriesIds(conn, col.Id);
            if (string.IsNullOrEmpty(col.LibraryId) && col.SeriesIds.Count > 0)
            {
                col.LibraryId = ResolveSeriesLibraryId(conn, col.SeriesIds[0]);
            }
        }

        return list;
    }

    public CollectionDto? GetCollectionById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, ordered, created_date, last_modified_date, library_id FROM collections WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        var dto = new CollectionDto
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Ordered = reader.GetInt32(2) != 0,
            CreatedDate = FromIso(reader.GetString(3)),
            LastModifiedDate = FromIso(reader.GetString(4)),
            LibraryId = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
        };
        reader.Close();
        dto.SeriesIds = GetCollectionSeriesIds(conn, dto.Id);
        if (string.IsNullOrEmpty(dto.LibraryId) && dto.SeriesIds.Count > 0)
        {
            dto.LibraryId = ResolveSeriesLibraryId(conn, dto.SeriesIds[0]);
        }
        return dto;
    }

    private static string ResolveSeriesLibraryId(SqliteConnection conn, string seriesId, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT library_id FROM series WHERE id = $sid";
        cmd.Parameters.AddWithValue("$sid", seriesId);
        return cmd.ExecuteScalar() as string ?? string.Empty;
    }

    private static string ResolveBookLibraryId(SqliteConnection conn, string bookId, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT library_id FROM books WHERE id = $bid";
        cmd.Parameters.AddWithValue("$bid", bookId);
        return cmd.ExecuteScalar() as string ?? string.Empty;
    }

    private static List<string> GetCollectionSeriesIds(SqliteConnection conn, string collectionId)
    {
        var ids = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT series_id FROM collection_series WHERE collection_id = $cid ORDER BY number ASC";
        cmd.Parameters.AddWithValue("$cid", collectionId);
        using var r = cmd.ExecuteReader();
        while (r.Read()) ids.Add(r.GetString(0));
        return ids;
    }

    public CollectionDto CreateCollection(CollectionCreationDto dto)
    {
        var id = Guid.NewGuid().ToString("N")[..16];
        var now = DateTime.UtcNow;

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        var libraryId = dto.SeriesIds.Count > 0 ? ResolveSeriesLibraryId(conn, dto.SeriesIds[0], tx) : string.Empty;
        var scopedSeriesIds = string.IsNullOrEmpty(libraryId)
            ? dto.SeriesIds
            : dto.SeriesIds.Where(sid => string.Equals(ResolveSeriesLibraryId(conn, sid, tx), libraryId, StringComparison.OrdinalIgnoreCase)).ToList();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO collections (id, name, ordered, created_date, last_modified_date, library_id)
                VALUES ($id, $name, $ordered, $created, $modified, $libraryId)
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$name", dto.Name.Trim());
            cmd.Parameters.AddWithValue("$ordered", dto.Ordered ? 1 : 0);
            cmd.Parameters.AddWithValue("$created", ToIso(now));
            cmd.Parameters.AddWithValue("$modified", ToIso(now));
            cmd.Parameters.AddWithValue("$libraryId", libraryId);
            cmd.ExecuteNonQuery();
        }

        ReplaceCollectionSeries(conn, tx, id, scopedSeriesIds);
        tx.Commit();

        return GetCollectionById(id)!;
    }

    public CollectionDto? UpdateCollection(string id, CollectionUpdateDto dto)
    {
        var existing = GetCollectionById(id);
        if (existing is null) return null;

        var now = DateTime.UtcNow;
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        var libraryId = existing.LibraryId;
        if (string.IsNullOrEmpty(libraryId) && dto.SeriesIds is { Count: > 0 })
        {
            libraryId = ResolveSeriesLibraryId(conn, dto.SeriesIds[0], tx);
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE collections SET name = $name, ordered = $ordered, last_modified_date = $modified, library_id = $libraryId
                WHERE id = $id
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$name", (dto.Name ?? existing.Name).Trim());
            cmd.Parameters.AddWithValue("$ordered", (dto.Ordered ?? existing.Ordered) ? 1 : 0);
            cmd.Parameters.AddWithValue("$modified", ToIso(now));
            cmd.Parameters.AddWithValue("$libraryId", libraryId);
            cmd.ExecuteNonQuery();
        }

        if (dto.SeriesIds is not null)
        {
            var scopedSeriesIds = string.IsNullOrEmpty(libraryId)
                ? dto.SeriesIds
                : dto.SeriesIds.Where(sid => string.Equals(ResolveSeriesLibraryId(conn, sid, tx), libraryId, StringComparison.OrdinalIgnoreCase)).ToList();
            ReplaceCollectionSeries(conn, tx, id, scopedSeriesIds);
        }

        tx.Commit();
        return GetCollectionById(id);
    }

    public bool DeleteCollection(string id)
    {
        DeleteThumbnailsForOwner("COLLECTION", id);
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM collections WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static void ReplaceCollectionSeries(SqliteConnection conn, SqliteTransaction tx, string collectionId, List<string> seriesIds)
    {
        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM collection_series WHERE collection_id = $cid";
            del.Parameters.AddWithValue("$cid", collectionId);
            del.ExecuteNonQuery();
        }

        var unique = seriesIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        for (var i = 0; i < unique.Count; i++)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT OR IGNORE INTO collection_series (collection_id, series_id, number)
                VALUES ($cid, $sid, $num)
                """;
            ins.Parameters.AddWithValue("$cid", collectionId);
            ins.Parameters.AddWithValue("$sid", unique[i]);
            ins.Parameters.AddWithValue("$num", i);
            ins.ExecuteNonQuery();
        }
    }

    // ─── Read Lists ─────────────────────────────────────────────────────────

    public List<ReadListDto> GetReadLists()
    {
        var list = new List<ReadListDto>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, summary, ordered, created_date, last_modified_date, library_id FROM readlists ORDER BY name COLLATE NOCASE";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ReadListDto
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Summary = reader.GetString(2),
                Ordered = reader.GetInt32(3) != 0,
                CreatedDate = FromIso(reader.GetString(4)),
                LastModifiedDate = FromIso(reader.GetString(5)),
                LibraryId = reader.IsDBNull(6) ? string.Empty : reader.GetString(6),
                BookIds = new List<string>(),
                Filtered = false,
            });
        }

        foreach (var rl in list)
        {
            rl.BookIds = GetReadListBookIds(conn, rl.Id);
            if (string.IsNullOrEmpty(rl.LibraryId) && rl.BookIds.Count > 0)
            {
                rl.LibraryId = ResolveBookLibraryId(conn, rl.BookIds[0]);
            }
        }

        return list;
    }

    public ReadListDto? GetReadListById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, summary, ordered, created_date, last_modified_date, library_id FROM readlists WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        var dto = new ReadListDto
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            Summary = reader.GetString(2),
            Ordered = reader.GetInt32(3) != 0,
            CreatedDate = FromIso(reader.GetString(4)),
            LastModifiedDate = FromIso(reader.GetString(5)),
            LibraryId = reader.IsDBNull(6) ? string.Empty : reader.GetString(6),
        };
        reader.Close();
        dto.BookIds = GetReadListBookIds(conn, dto.Id);
        if (string.IsNullOrEmpty(dto.LibraryId) && dto.BookIds.Count > 0)
        {
            dto.LibraryId = ResolveBookLibraryId(conn, dto.BookIds[0]);
        }
        return dto;
    }

    private static List<string> GetReadListBookIds(SqliteConnection conn, string readListId)
    {
        var ids = new List<string>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT book_id FROM readlist_books WHERE readlist_id = $rid ORDER BY number ASC";
        cmd.Parameters.AddWithValue("$rid", readListId);
        using var r = cmd.ExecuteReader();
        while (r.Read()) ids.Add(r.GetString(0));
        return ids;
    }

    public ReadListDto CreateReadList(ReadListCreationDto dto)
    {
        var id = Guid.NewGuid().ToString("N")[..16];
        var now = DateTime.UtcNow;

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        var libraryId = dto.BookIds.Count > 0 ? ResolveBookLibraryId(conn, dto.BookIds[0], tx) : string.Empty;
        var scopedBookIds = string.IsNullOrEmpty(libraryId)
            ? dto.BookIds
            : dto.BookIds.Where(bid => string.Equals(ResolveBookLibraryId(conn, bid, tx), libraryId, StringComparison.OrdinalIgnoreCase)).ToList();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO readlists (id, name, summary, ordered, created_date, last_modified_date, library_id)
                VALUES ($id, $name, $summary, $ordered, $created, $modified, $libraryId)
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$name", dto.Name.Trim());
            cmd.Parameters.AddWithValue("$summary", dto.Summary ?? string.Empty);
            cmd.Parameters.AddWithValue("$ordered", dto.Ordered ? 1 : 0);
            cmd.Parameters.AddWithValue("$created", ToIso(now));
            cmd.Parameters.AddWithValue("$modified", ToIso(now));
            cmd.Parameters.AddWithValue("$libraryId", libraryId);
            cmd.ExecuteNonQuery();
        }

        ReplaceReadListBooks(conn, tx, id, scopedBookIds);
        tx.Commit();

        return GetReadListById(id)!;
    }

    public ReadListDto? UpdateReadList(string id, ReadListUpdateDto dto)
    {
        var existing = GetReadListById(id);
        if (existing is null) return null;

        var now = DateTime.UtcNow;
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        var libraryId = existing.LibraryId;
        if (string.IsNullOrEmpty(libraryId) && dto.BookIds is { Count: > 0 })
        {
            libraryId = ResolveBookLibraryId(conn, dto.BookIds[0], tx);
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE readlists SET name = $name, summary = $summary, ordered = $ordered, last_modified_date = $modified, library_id = $libraryId
                WHERE id = $id
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$name", (dto.Name ?? existing.Name).Trim());
            cmd.Parameters.AddWithValue("$summary", dto.Summary ?? existing.Summary);
            cmd.Parameters.AddWithValue("$ordered", (dto.Ordered ?? existing.Ordered) ? 1 : 0);
            cmd.Parameters.AddWithValue("$modified", ToIso(now));
            cmd.Parameters.AddWithValue("$libraryId", libraryId);
            cmd.ExecuteNonQuery();
        }

        if (dto.BookIds is not null)
        {
            var scopedBookIds = string.IsNullOrEmpty(libraryId)
                ? dto.BookIds
                : dto.BookIds.Where(bid => string.Equals(ResolveBookLibraryId(conn, bid, tx), libraryId, StringComparison.OrdinalIgnoreCase)).ToList();
            ReplaceReadListBooks(conn, tx, id, scopedBookIds);
        }

        tx.Commit();
        return GetReadListById(id);
    }

    public bool DeleteReadList(string id)
    {
        DeleteThumbnailsForOwner("READLIST", id);
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM readlists WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static void ReplaceReadListBooks(SqliteConnection conn, SqliteTransaction tx, string readListId, List<string> bookIds)
    {
        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM readlist_books WHERE readlist_id = $rid";
            del.Parameters.AddWithValue("$rid", readListId);
            del.ExecuteNonQuery();
        }

        var unique = bookIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        for (var i = 0; i < unique.Count; i++)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT OR IGNORE INTO readlist_books (readlist_id, book_id, number)
                VALUES ($rid, $bid, $num)
                """;
            ins.Parameters.AddWithValue("$rid", readListId);
            ins.Parameters.AddWithValue("$bid", unique[i]);
            ins.Parameters.AddWithValue("$num", i);
            ins.ExecuteNonQuery();
        }
    }

    // ─── Thumbnails ─────────────────────────────────────────────────────────

    public List<KomgaThumbnailRow> GetThumbnails(string ownerType, string ownerId)
    {
        var list = new List<KomgaThumbnailRow>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, owner_type, owner_id, type, selected, media_type, width, height, file_size, file_path
            FROM thumbnails WHERE owner_type = $ot AND owner_id = $oid
            """;
        cmd.Parameters.AddWithValue("$ot", ownerType);
        cmd.Parameters.AddWithValue("$oid", ownerId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(ReadThumbnailRow(reader));
        return list;
    }

    public KomgaThumbnailRow? GetThumbnailById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, owner_type, owner_id, type, selected, media_type, width, height, file_size, file_path
            FROM thumbnails WHERE id = $id
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadThumbnailRow(reader) : null;
    }

    public KomgaThumbnailRow? GetSelectedThumbnail(string ownerType, string ownerId)
    {
        var all = GetThumbnails(ownerType, ownerId);
        return all.FirstOrDefault(t => t.Selected) ?? all.FirstOrDefault();
    }

    public KomgaThumbnailRow SaveThumbnail(
        string ownerType,
        string ownerId,
        string type,
        bool selected,
        string mediaType,
        int width,
        int height,
        byte[] bytes,
        string? fixedId = null)
    {
        var id = fixedId ?? Guid.NewGuid().ToString("N")[..16];
        var ext = mediaType.Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png"
            : mediaType.Contains("webp", StringComparison.OrdinalIgnoreCase) ? ".webp"
            : ".jpg";
        var fileName = $"{ownerType.ToLowerInvariant()}_{ownerId}_{id}{ext}";
        var filePath = Path.Combine(ThumbnailsDirectory, fileName);
        File.WriteAllBytes(filePath, bytes);

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        if (selected)
        {
            using var clearCmd = conn.CreateCommand();
            clearCmd.Transaction = tx;
            clearCmd.CommandText = "UPDATE thumbnails SET selected = 0 WHERE owner_type = $ot AND owner_id = $oid";
            clearCmd.Parameters.AddWithValue("$ot", ownerType);
            clearCmd.Parameters.AddWithValue("$oid", ownerId);
            clearCmd.ExecuteNonQuery();
        }

        using var ins = conn.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = """
            INSERT INTO thumbnails (id, owner_type, owner_id, type, selected, media_type, width, height, file_size, file_path)
            VALUES ($id, $ot, $oid, $type, $sel, $mt, $w, $h, $fs, $fp)
            ON CONFLICT(id) DO UPDATE SET
                selected = excluded.selected,
                media_type = excluded.media_type,
                width = excluded.width,
                height = excluded.height,
                file_size = excluded.file_size,
                file_path = excluded.file_path
            """;
        ins.Parameters.AddWithValue("$id", id);
        ins.Parameters.AddWithValue("$ot", ownerType);
        ins.Parameters.AddWithValue("$oid", ownerId);
        ins.Parameters.AddWithValue("$type", type);
        ins.Parameters.AddWithValue("$sel", selected ? 1 : 0);
        ins.Parameters.AddWithValue("$mt", mediaType);
        ins.Parameters.AddWithValue("$w", width);
        ins.Parameters.AddWithValue("$h", height);
        ins.Parameters.AddWithValue("$fs", bytes.Length);
        ins.Parameters.AddWithValue("$fp", filePath);
        ins.ExecuteNonQuery();

        tx.Commit();

        return new KomgaThumbnailRow
        {
            Id = id,
            OwnerType = ownerType,
            OwnerId = ownerId,
            Type = type,
            Selected = selected,
            MediaType = mediaType,
            Width = width,
            Height = height,
            FileSize = bytes.Length,
            FilePath = filePath,
        };
    }

    public bool SelectThumbnail(string ownerType, string ownerId, string thumbnailId)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using (var clear = conn.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "UPDATE thumbnails SET selected = 0 WHERE owner_type = $ot AND owner_id = $oid";
            clear.Parameters.AddWithValue("$ot", ownerType);
            clear.Parameters.AddWithValue("$oid", ownerId);
            clear.ExecuteNonQuery();
        }

        int updated;
        using (var sel = conn.CreateCommand())
        {
            sel.Transaction = tx;
            sel.CommandText = "UPDATE thumbnails SET selected = 1 WHERE id = $id AND owner_type = $ot AND owner_id = $oid";
            sel.Parameters.AddWithValue("$id", thumbnailId);
            sel.Parameters.AddWithValue("$ot", ownerType);
            sel.Parameters.AddWithValue("$oid", ownerId);
            updated = sel.ExecuteNonQuery();
        }

        tx.Commit();
        return updated > 0;
    }

    public bool DeleteThumbnail(string ownerType, string ownerId, string thumbnailId)
    {
        var thumb = GetThumbnailById(thumbnailId);
        if (thumb is null || thumb.OwnerType != ownerType || thumb.OwnerId != ownerId) return false;

        try
        {
            if (File.Exists(thumb.FilePath)) File.Delete(thumb.FilePath);
        }
        catch { }

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM thumbnails WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", thumbnailId);
        return cmd.ExecuteNonQuery() > 0;
    }

    public void DeleteThumbnailsForOwner(string ownerType, string ownerId)
    {
        var thumbs = GetThumbnails(ownerType, ownerId);
        foreach (var t in thumbs)
        {
            try
            {
                if (File.Exists(t.FilePath)) File.Delete(t.FilePath);
            }
            catch { }
        }

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM thumbnails WHERE owner_type = $ot AND owner_id = $oid";
        cmd.Parameters.AddWithValue("$ot", ownerType);
        cmd.Parameters.AddWithValue("$oid", ownerId);
        cmd.ExecuteNonQuery();
    }

    // ─── Client Settings ────────────────────────────────────────────────────

    public Dictionary<string, ClientSettingDto> GetClientSettings(string scope)
    {
        var dict = new Dictionary<string, ClientSettingDto>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, value, allow_unauthorized FROM client_settings WHERE scope = $scope";
        cmd.Parameters.AddWithValue("$scope", scope);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            dict[r.GetString(0)] = new ClientSettingDto
            {
                Value = r.GetString(1),
                AllowUnauthorized = scope == "GLOBAL" ? r.GetInt32(2) != 0 : null,
            };
        }
        return dict;
    }

    public void SaveClientSettings(string scope, Dictionary<string, (string Value, bool AllowUnauthorized)> entries)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        foreach (var (key, val) in entries)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO client_settings (scope, key, value, allow_unauthorized)
                VALUES ($scope, $key, $value, $allow)
                ON CONFLICT(scope, key) DO UPDATE SET
                    value = excluded.value,
                    allow_unauthorized = excluded.allow_unauthorized
                """;
            cmd.Parameters.AddWithValue("$scope", scope);
            cmd.Parameters.AddWithValue("$key", key);
            cmd.Parameters.AddWithValue("$value", val.Value);
            cmd.Parameters.AddWithValue("$allow", val.AllowUnauthorized ? 1 : 0);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    // ─── Counts ─────────────────────────────────────────────────────────────

    public (int Libraries, int Series, int Books) GetCounts()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM libraries), (SELECT COUNT(*) FROM series), (SELECT COUNT(*) FROM books)";
        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)) : (0, 0, 0);
    }

    // ─── Row Readers ────────────────────────────────────────────────────────

    private static KomgaSeriesRow ReadSeriesRow(SqliteDataReader r)
    {
        return new KomgaSeriesRow
        {
            Id = r.GetString(0),
            LibraryId = r.GetString(1),
            Name = r.GetString(2),
            Url = r.GetString(3),
            Oneshot = r.GetInt32(4) != 0,
            Deleted = r.GetInt32(5) != 0,
            Created = FromIso(r.GetString(6)),
            LastModified = FromIso(r.GetString(7)),
            FileLastModified = FromIso(r.GetString(8)),
            Metadata = JsonSerializer.Deserialize<SeriesMetadataDto>(r.GetString(9), JsonOptions) ?? new SeriesMetadataDto(),
        };
    }

    private static KomgaBookRow ReadBookRow(SqliteDataReader r)
    {
        return new KomgaBookRow
        {
            Id = r.GetString(0),
            SeriesId = r.GetString(1),
            LibraryId = r.GetString(2),
            Name = r.GetString(3),
            Url = r.GetString(4),
            Number = r.GetInt32(5),
            Oneshot = r.GetInt32(6) != 0,
            Deleted = r.GetInt32(7) != 0,
            SizeBytes = r.GetInt64(8),
            FileHash = r.GetString(9),
            Created = FromIso(r.GetString(10)),
            LastModified = FromIso(r.GetString(11)),
            FileLastModified = FromIso(r.GetString(12)),
            Media = JsonSerializer.Deserialize<MediaDto>(r.GetString(13), JsonOptions) ?? new MediaDto(),
            Pages = JsonSerializer.Deserialize<List<PageDto>>(r.GetString(14), JsonOptions) ?? new List<PageDto>(),
            Metadata = JsonSerializer.Deserialize<BookMetadataDto>(r.GetString(15), JsonOptions) ?? new BookMetadataDto(),
        };
    }

    private static KomgaThumbnailRow ReadThumbnailRow(SqliteDataReader r)
    {
        return new KomgaThumbnailRow
        {
            Id = r.GetString(0),
            OwnerType = r.GetString(1),
            OwnerId = r.GetString(2),
            Type = r.GetString(3),
            Selected = r.GetInt32(4) != 0,
            MediaType = r.GetString(5),
            Width = r.GetInt32(6),
            Height = r.GetInt32(7),
            FileSize = r.GetInt64(8),
            FilePath = r.GetString(9),
        };
    }
}
