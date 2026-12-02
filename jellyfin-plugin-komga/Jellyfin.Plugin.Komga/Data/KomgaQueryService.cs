using System.Globalization;
using System.Text.Json;
using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Komga.Data;

public class KomgaQueryService
{
    private readonly KomgaDb _db;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;

    public KomgaQueryService(
        KomgaDb db,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager)
    {
        _db = db;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
    }

    public List<LibraryDto> GetVisibleLibraries(KomgaAuthResult auth)
    {
        return _db.GetLibraries()
            .Select(x => x.Dto)
            .Where(l => auth.AllLibrariesAllowed || auth.AllowedLibraryIds.Contains(l.Id))
            .ToList();
    }

    public bool IsLibraryAllowed(KomgaAuthResult auth, string libraryId)
    {
        return auth.AllLibrariesAllowed || auth.AllowedLibraryIds.Contains(libraryId);
    }

    private HashSet<string> AllowedLibraryIdSet(KomgaAuthResult auth)
    {
        return GetVisibleLibraries(auth).Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public List<SeriesDto> GetAllVisibleSeries(KomgaAuthResult auth)
    {
        var allowedLibs = AllowedLibraryIdSet(auth);
        var seriesRows = _db.GetAllSeriesRows(allowedLibs);
        var bookRows = _db.GetAllBookRows(allowedLibs);
        var progressByBook = _db.GetReadProgressByUser(auth.KomgaUser.Id);
        var booksBySeries = bookRows.GroupBy(b => b.SeriesId).ToDictionary(g => g.Key, g => g.ToList());

        var result = new List<SeriesDto>(seriesRows.Count);
        foreach (var sr in seriesRows)
        {
            if (!IsSeriesAllowedByRestrictions(auth, sr)) continue;
            booksBySeries.TryGetValue(sr.Id, out var sBooks);
            sBooks ??= new List<KomgaBookRow>();
            result.Add(BuildSeriesDto(sr, sBooks, progressByBook));
        }

        return result;
    }

    public SeriesDto? GetSeriesById(KomgaAuthResult auth, string seriesId)
    {
        var sr = _db.GetSeriesRow(seriesId);
        if (sr is null || !IsLibraryAllowed(auth, sr.LibraryId) || !IsSeriesAllowedByRestrictions(auth, sr))
        {
            return null;
        }

        var sBooks = _db.GetBooksBySeries(seriesId);
        var progress = _db.GetReadProgressByUser(auth.KomgaUser.Id);
        return BuildSeriesDto(sr, sBooks, progress);
    }

    public List<BookDto> GetAllVisibleBooks(KomgaAuthResult auth)
    {
        var allowedLibs = AllowedLibraryIdSet(auth);
        var seriesById = _db.GetAllSeriesRows(allowedLibs)
            .Where(sr => IsSeriesAllowedByRestrictions(auth, sr))
            .ToDictionary(s => s.Id, s => s);

        var bookRows = _db.GetAllBookRows(allowedLibs);
        var progressByBook = _db.GetReadProgressByUser(auth.KomgaUser.Id);

        var result = new List<BookDto>(bookRows.Count);
        foreach (var br in bookRows)
        {
            if (!seriesById.TryGetValue(br.SeriesId, out var sr)) continue;
            progressByBook.TryGetValue(br.Id, out var rp);
            result.Add(BuildBookDto(br, sr, rp));
        }
        return result;
    }

    public BookDto? GetBookById(KomgaAuthResult auth, string bookId)
    {
        var br = _db.GetBookRow(bookId);
        if (br is null || !IsLibraryAllowed(auth, br.LibraryId)) return null;

        var sr = _db.GetSeriesRow(br.SeriesId);
        if (sr is null || !IsSeriesAllowedByRestrictions(auth, sr)) return null;

        var rp = _db.GetReadProgress(br.Id, auth.KomgaUser.Id);
        return BuildBookDto(br, sr, rp);
    }

    private static bool IsSeriesAllowedByRestrictions(KomgaAuthResult auth, KomgaSeriesRow sr)
    {
        if (auth.KomgaUser.AgeRestriction is { Age: var maxAge } && sr.Metadata.AgeRating is { } rating && rating > maxAge)
        {
            return false;
        }

        if (auth.KomgaUser.LabelsExclude.Count > 0 &&
            sr.Metadata.SharingLabels.Any(l => auth.KomgaUser.LabelsExclude.Contains(l, StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (auth.KomgaUser.LabelsAllow.Count > 0 &&
            !sr.Metadata.SharingLabels.Any(l => auth.KomgaUser.LabelsAllow.Contains(l, StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        return true;
    }

    public static SeriesDto BuildSeriesDto(
        KomgaSeriesRow sr,
        List<KomgaBookRow> books,
        Dictionary<string, ReadProgressDto> progressByBook)
    {
        var activeBooks = books.Where(b => !b.Deleted).ToList();
        var readCount = 0;
        var inProgressCount = 0;
        var unreadCount = 0;

        foreach (var b in activeBooks)
        {
            if (progressByBook.TryGetValue(b.Id, out var rp))
            {
                if (rp.Completed) readCount++;
                else inProgressCount++;
            }
            else
            {
                unreadCount++;
            }
        }

        var authors = activeBooks
            .SelectMany(b => b.Metadata.Authors)
            .GroupBy(a => (a.Name.ToLowerInvariant(), a.Role.ToLowerInvariant()))
            .Select(g => g.First())
            .ToList();

        var tags = activeBooks
            .SelectMany(b => b.Metadata.Tags)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var releaseDate = activeBooks
            .Select(b => b.Metadata.ReleaseDate)
            .Where(d => d.HasValue)
            .OrderBy(d => d)
            .FirstOrDefault();

        var summaryBook = activeBooks
            .OrderBy(b => b.Metadata.NumberSort)
            .FirstOrDefault(b => !string.IsNullOrWhiteSpace(b.Metadata.Summary));

        return new SeriesDto
        {
            Id = sr.Id,
            LibraryId = sr.LibraryId,
            Name = sr.Name,
            Url = sr.Url,
            Created = sr.Created,
            LastModified = sr.LastModified,
            FileLastModified = sr.FileLastModified,
            BooksCount = activeBooks.Count,
            BooksReadCount = readCount,
            BooksUnreadCount = unreadCount,
            BooksInProgressCount = inProgressCount,
            Metadata = sr.Metadata,
            BooksMetadata = new BookMetadataAggregationDto
            {
                Authors = authors,
                Tags = tags,
                ReleaseDate = releaseDate,
                Summary = summaryBook?.Metadata.Summary ?? string.Empty,
                SummaryNumber = summaryBook?.Metadata.Number ?? string.Empty,
                NotableEntities = new List<NotableEntityDto>(),
                Created = sr.Created,
                LastModified = sr.LastModified,
            },
            Deleted = sr.Deleted,
            Oneshot = sr.Oneshot,
        };
    }

    public static BookDto BuildBookDto(KomgaBookRow br, KomgaSeriesRow sr, ReadProgressDto? rp)
    {
        return new BookDto
        {
            Id = br.Id,
            SeriesId = br.SeriesId,
            SeriesTitle = sr.Metadata.Title,
            LibraryId = br.LibraryId,
            Name = br.Name,
            Url = br.Url,
            Number = br.Number,
            Created = br.Created,
            LastModified = br.LastModified,
            FileLastModified = br.FileLastModified,
            SizeBytes = br.SizeBytes,
            Size = ArchiveReader.FormatSize(br.SizeBytes),
            Media = br.Media,
            Metadata = br.Metadata,
            ReadProgress = rp,
            Deleted = br.Deleted,
            FileHash = br.FileHash,
            Oneshot = br.Oneshot,
        };
    }

    // ─── Search & Filtering ─────────────────────────────────────────────────

    internal static string UnescapeLuceneSearch(string raw)
    {
        var trimmed = raw.Trim();
        if (!trimmed.Contains('\\')) return trimmed;
        return System.Text.RegularExpressions.Regex.Replace(trimmed, @"\\([\-+&|!(){}\[\]^""~*?:\\/])", "$1");
    }

    public List<SeriesDto> SearchSeries(KomgaAuthResult auth, SearchRequestDto? search, IEnumerable<string>? sortParams)
    {
        var all = GetAllVisibleSeries(auth);
        var collectionsById = _db.GetCollections().ToDictionary(c => c.Id, c => c.SeriesIds.ToHashSet(StringComparer.OrdinalIgnoreCase));
        var progressByBook = _db.GetReadProgressByUser(auth.KomgaUser.Id);
        var booksBySeries = _db.GetAllBookRows(AllowedLibraryIdSet(auth))
            .GroupBy(b => b.SeriesId)
            .ToDictionary(g => g.Key, g => g.ToList());

        IEnumerable<SeriesDto> filtered = all;

        if (!string.IsNullOrWhiteSpace(search?.FullTextSearch))
        {
            var term = UnescapeLuceneSearch(search.FullTextSearch);
            filtered = filtered.Where(s =>
                s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Metadata.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Metadata.Summary.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Metadata.Tags.Any(t => t.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                s.Metadata.Genres.Any(g => g.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                s.BooksMetadata.Authors.Any(a => a.Name.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        if (search?.Condition is { ValueKind: JsonValueKind.Object } cond)
        {
            filtered = filtered.Where(s => MatchesSeriesCondition(s, cond, collectionsById));
        }

        return SortSeries(filtered.ToList(), sortParams, booksBySeries, progressByBook);
    }

    public List<BookDto> SearchBooks(KomgaAuthResult auth, SearchRequestDto? search, IEnumerable<string>? sortParams)
    {
        var all = GetAllVisibleBooks(auth);
        var readListsById = _db.GetReadLists().ToDictionary(r => r.Id, r => r.BookIds.ToHashSet(StringComparer.OrdinalIgnoreCase));

        IEnumerable<BookDto> filtered = all;

        if (!string.IsNullOrWhiteSpace(search?.FullTextSearch))
        {
            var term = UnescapeLuceneSearch(search.FullTextSearch);
            filtered = filtered.Where(b =>
                b.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                b.Metadata.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                b.SeriesTitle.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                b.Metadata.Summary.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                b.Metadata.Authors.Any(a => a.Name.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        if (search?.Condition is { ValueKind: JsonValueKind.Object } cond)
        {
            filtered = filtered.Where(b => MatchesBookCondition(b, cond, readListsById));
        }

        return SortBooks(filtered.ToList(), sortParams);
    }

    private static bool MatchesSeriesCondition(
        SeriesDto s,
        JsonElement cond,
        Dictionary<string, HashSet<string>> collectionsById)
    {
        if (cond.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in allOf.EnumerateArray())
            {
                if (!MatchesSeriesCondition(s, item, collectionsById)) return false;
            }
            return true;
        }

        if (cond.TryGetProperty("anyOf", out var anyOf) && anyOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in anyOf.EnumerateArray())
            {
                if (MatchesSeriesCondition(s, item, collectionsById)) return true;
            }
            return false;
        }

        if (cond.TryGetProperty("libraryId", out var libOp))
            return EvalStringEq(libOp, s.LibraryId);
        if (cond.TryGetProperty("collectionId", out var colOp))
            return EvalCollectionContains(colOp, s.Id, collectionsById);
        if (cond.TryGetProperty("deleted", out var delOp))
            return EvalBool(delOp, s.Deleted);
        if (cond.TryGetProperty("oneShot", out var oneOp))
            return EvalBool(oneOp, s.Oneshot);
        if (cond.TryGetProperty("complete", out var compOp))
            return EvalBool(compOp, s.Metadata.TotalBookCount.HasValue && s.BooksCount >= s.Metadata.TotalBookCount.Value);
        if (cond.TryGetProperty("title", out var titleOp))
            return EvalStringOp(titleOp, s.Metadata.Title);
        if (cond.TryGetProperty("titleSort", out var tsOp))
            return EvalStringOp(tsOp, s.Metadata.TitleSort);
        if (cond.TryGetProperty("publisher", out var pubOp))
            return EvalStringEq(pubOp, s.Metadata.Publisher);
        if (cond.TryGetProperty("language", out var langOp))
            return EvalStringEq(langOp, s.Metadata.Language);
        if (cond.TryGetProperty("seriesStatus", out var statusOp))
            return EvalStringEq(statusOp, s.Metadata.Status);
        if (cond.TryGetProperty("genre", out var genreOp))
            return EvalCollectionString(genreOp, s.Metadata.Genres);
        if (cond.TryGetProperty("tag", out var tagOp))
            return EvalCollectionString(tagOp, s.Metadata.Tags.Concat(s.BooksMetadata.Tags).Distinct(StringComparer.OrdinalIgnoreCase));
        if (cond.TryGetProperty("sharingLabel", out var shareOp))
            return EvalCollectionString(shareOp, s.Metadata.SharingLabels);
        if (cond.TryGetProperty("ageRating", out var ageOp))
            return EvalNullableInt(ageOp, s.Metadata.AgeRating);
        if (cond.TryGetProperty("releaseDate", out var relOp))
            return EvalDate(relOp, s.BooksMetadata.ReleaseDate);
        if (cond.TryGetProperty("author", out var authOp))
            return EvalAuthor(authOp, s.BooksMetadata.Authors);
        if (cond.TryGetProperty("readStatus", out var readOp))
        {
            var status = s.BooksReadCount == s.BooksCount && s.BooksCount > 0 ? "READ"
                : (s.BooksInProgressCount > 0 || (s.BooksReadCount > 0 && s.BooksUnreadCount > 0)) ? "IN_PROGRESS"
                : "UNREAD";
            return EvalStringEq(readOp, status);
        }

        return true;
    }

    private static bool MatchesBookCondition(
        BookDto b,
        JsonElement cond,
        Dictionary<string, HashSet<string>> readListsById)
    {
        if (cond.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in allOf.EnumerateArray())
            {
                if (!MatchesBookCondition(b, item, readListsById)) return false;
            }
            return true;
        }

        if (cond.TryGetProperty("anyOf", out var anyOf) && anyOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in anyOf.EnumerateArray())
            {
                if (MatchesBookCondition(b, item, readListsById)) return true;
            }
            return false;
        }

        if (cond.TryGetProperty("libraryId", out var libOp))
            return EvalStringEq(libOp, b.LibraryId);
        if (cond.TryGetProperty("seriesId", out var serOp))
            return EvalStringEq(serOp, b.SeriesId);
        if (cond.TryGetProperty("readListId", out var rlOp))
            return EvalCollectionContains(rlOp, b.Id, readListsById);
        if (cond.TryGetProperty("deleted", out var delOp))
            return EvalBool(delOp, b.Deleted);
        if (cond.TryGetProperty("oneShot", out var oneOp))
            return EvalBool(oneOp, b.Oneshot);
        if (cond.TryGetProperty("title", out var titleOp))
            return EvalStringOp(titleOp, b.Metadata.Title);
        if (cond.TryGetProperty("tag", out var tagOp))
            return EvalCollectionString(tagOp, b.Metadata.Tags);
        if (cond.TryGetProperty("mediaStatus", out var msOp))
            return EvalStringEq(msOp, b.Media.Status);
        if (cond.TryGetProperty("mediaProfile", out var mpOp))
            return EvalStringEq(mpOp, b.Media.MediaProfile);
        if (cond.TryGetProperty("numberSort", out var nsOp))
            return EvalFloat(nsOp, b.Metadata.NumberSort);
        if (cond.TryGetProperty("releaseDate", out var relOp))
            return EvalDate(relOp, b.Metadata.ReleaseDate);
        if (cond.TryGetProperty("author", out var authOp))
            return EvalAuthor(authOp, b.Metadata.Authors);
        if (cond.TryGetProperty("readStatus", out var readOp))
        {
            var status = b.ReadProgress is null ? "UNREAD"
                : b.ReadProgress.Completed ? "READ"
                : "IN_PROGRESS";
            return EvalStringEq(readOp, status);
        }

        return true;
    }

    private static string GetOp(JsonElement el) =>
        el.TryGetProperty("operator", out var op) ? (op.GetString() ?? string.Empty).ToLowerInvariant() : string.Empty;

    private static bool EvalBool(JsonElement el, bool actual)
    {
        var op = GetOp(el);
        return op switch
        {
            "istrue" => actual,
            "isfalse" => !actual,
            _ => true,
        };
    }

    private static bool EvalStringEq(JsonElement el, string actual)
    {
        var op = GetOp(el);
        var val = el.TryGetProperty("value", out var v) ? v.GetString() ?? string.Empty : string.Empty;
        return op switch
        {
            "is" => string.Equals(actual, val, StringComparison.OrdinalIgnoreCase),
            "isnot" => !string.Equals(actual, val, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
    }

    private static bool EvalStringOp(JsonElement el, string actual)
    {
        var op = GetOp(el);
        var val = el.TryGetProperty("value", out var v) ? v.GetString() ?? string.Empty : string.Empty;
        return op switch
        {
            "is" => string.Equals(actual, val, StringComparison.OrdinalIgnoreCase),
            "isnot" => !string.Equals(actual, val, StringComparison.OrdinalIgnoreCase),
            "contains" => actual.Contains(val, StringComparison.OrdinalIgnoreCase),
            "doesnotcontain" => !actual.Contains(val, StringComparison.OrdinalIgnoreCase),
            "beginswith" => actual.StartsWith(val, StringComparison.OrdinalIgnoreCase),
            "doesnotbeginwith" => !actual.StartsWith(val, StringComparison.OrdinalIgnoreCase),
            "endswith" => actual.EndsWith(val, StringComparison.OrdinalIgnoreCase),
            "doesnotendwith" => !actual.EndsWith(val, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
    }

    private static bool EvalCollectionString(JsonElement el, IEnumerable<string> items)
    {
        var op = GetOp(el);
        var list = items.ToList();
        if (op == "isnull") return list.Count == 0;
        if (op == "isnotnull") return list.Count > 0;
        var val = el.TryGetProperty("value", out var v) ? v.GetString() ?? string.Empty : string.Empty;
        var contains = list.Any(x => string.Equals(x, val, StringComparison.OrdinalIgnoreCase));
        return op switch
        {
            "is" => contains,
            "isnot" => !contains,
            _ => true,
        };
    }

    private static bool EvalCollectionContains(JsonElement el, string itemId, Dictionary<string, HashSet<string>> map)
    {
        var op = GetOp(el);
        var targetId = el.TryGetProperty("value", out var v) ? v.GetString() ?? string.Empty : string.Empty;
        var contains = map.TryGetValue(targetId, out var set) && set.Contains(itemId);
        return op switch
        {
            "is" => contains,
            "isnot" => !contains,
            _ => true,
        };
    }

    private static bool EvalNullableInt(JsonElement el, int? actual)
    {
        var op = GetOp(el);
        if (op == "isnull") return !actual.HasValue;
        if (op == "isnotnull") return actual.HasValue;
        if (!actual.HasValue) return false;
        if (!el.TryGetProperty("value", out var v) || !v.TryGetInt32(out var target)) return true;

        return op switch
        {
            "is" => actual.Value == target,
            "isnot" => actual.Value != target,
            "greaterthan" => actual.Value > target,
            "lessthan" => actual.Value < target,
            _ => true,
        };
    }

    private static bool EvalFloat(JsonElement el, float actual)
    {
        var op = GetOp(el);
        if (!el.TryGetProperty("value", out var v) || !v.TryGetSingle(out var target)) return true;
        return op switch
        {
            "is" => Math.Abs(actual - target) < 0.0001f,
            "isnot" => Math.Abs(actual - target) >= 0.0001f,
            "greaterthan" => actual > target,
            "lessthan" => actual < target,
            _ => true,
        };
    }

    private static bool EvalDate(JsonElement el, DateTime? actual)
    {
        var op = GetOp(el);
        if (op == "isnull") return !actual.HasValue;
        if (op == "isnotnull") return actual.HasValue;
        if (!actual.HasValue) return false;

        if (el.TryGetProperty("dateTime", out var dtEl) && DateTime.TryParse(dtEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
        {
            return op switch
            {
                "before" => actual.Value < dt,
                "after" => actual.Value > dt,
                _ => true,
            };
        }

        return true;
    }

    private static bool EvalAuthor(JsonElement el, List<AuthorDto> authors)
    {
        var op = GetOp(el);
        if (!el.TryGetProperty("value", out var valEl) || valEl.ValueKind != JsonValueKind.Object) return true;
        var name = valEl.TryGetProperty("name", out var n) ? n.GetString() : null;
        var role = valEl.TryGetProperty("role", out var r) ? r.GetString() : null;

        var matched = authors.Any(a =>
            (string.IsNullOrEmpty(name) || string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(role) || string.Equals(a.Role, role, StringComparison.OrdinalIgnoreCase)));

        return op switch
        {
            "is" => matched,
            "isnot" => !matched,
            _ => true,
        };
    }

    // ─── Sorting ────────────────────────────────────────────────────────────

    private static (string Key, bool Desc) ParseSort(string? sortSpec, string defaultKey, bool defaultDesc)
    {
        if (string.IsNullOrWhiteSpace(sortSpec)) return (defaultKey, defaultDesc);
        var parts = sortSpec.Split(',', StringSplitOptions.TrimEntries);
        var key = parts[0];
        var desc = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
        return (key, desc);
    }

    public static List<SeriesDto> SortSeries(
        List<SeriesDto> items,
        IEnumerable<string>? sortParams,
        Dictionary<string, List<KomgaBookRow>> booksBySeries,
        Dictionary<string, ReadProgressDto> progressByBook)
    {
        var firstSort = sortParams?.FirstOrDefault();
        var (key, desc) = ParseSort(firstSort, "metadata.titleSort", false);

        if (key.Equals("random", StringComparison.OrdinalIgnoreCase))
        {
            var rng = Random.Shared;
            return items.OrderBy(_ => rng.Next()).ToList();
        }

        IOrderedEnumerable<SeriesDto> ordered = key.ToLowerInvariant() switch
        {
            "createddate" or "created" => desc ? items.OrderByDescending(s => s.Created) : items.OrderBy(s => s.Created),
            "lastmodifieddate" or "lastmodified" => desc ? items.OrderByDescending(s => s.LastModified) : items.OrderBy(s => s.LastModified),
            "filelastmodified" => desc ? items.OrderByDescending(s => s.FileLastModified) : items.OrderBy(s => s.FileLastModified),
            "bookscount" => desc ? items.OrderByDescending(s => s.BooksCount) : items.OrderBy(s => s.BooksCount),
            "name" => desc ? items.OrderByDescending(s => s.Name, NaturalSortComparer.Instance) : items.OrderBy(s => s.Name, NaturalSortComparer.Instance),
            "booksmetadata.releasedate" => desc
                ? items.OrderByDescending(s => s.BooksMetadata.ReleaseDate ?? DateTime.MinValue)
                : items.OrderBy(s => s.BooksMetadata.ReleaseDate ?? DateTime.MaxValue),
            "readdate" => desc
                ? items.OrderByDescending(s => LatestSeriesReadDate(s.Id, booksBySeries, progressByBook))
                : items.OrderBy(s => LatestSeriesReadDate(s.Id, booksBySeries, progressByBook)),
            _ => desc
                ? items.OrderByDescending(s => s.Metadata.TitleSort, NaturalSortComparer.Instance)
                : items.OrderBy(s => s.Metadata.TitleSort, NaturalSortComparer.Instance),
        };

        return ordered.ToList();
    }

    private static DateTime LatestSeriesReadDate(
        string seriesId,
        Dictionary<string, List<KomgaBookRow>> booksBySeries,
        Dictionary<string, ReadProgressDto> progressByBook)
    {
        if (!booksBySeries.TryGetValue(seriesId, out var books)) return DateTime.MinValue;
        var max = DateTime.MinValue;
        foreach (var b in books)
        {
            if (progressByBook.TryGetValue(b.Id, out var rp) && rp.ReadDate > max)
            {
                max = rp.ReadDate;
            }
        }
        return max;
    }

    public static List<BookDto> SortBooks(List<BookDto> items, IEnumerable<string>? sortParams)
    {
        var firstSort = sortParams?.FirstOrDefault();
        var (key, desc) = ParseSort(firstSort, "metadata.numberSort", false);

        if (key.Equals("random", StringComparison.OrdinalIgnoreCase))
        {
            var rng = Random.Shared;
            return items.OrderBy(_ => rng.Next()).ToList();
        }

        IOrderedEnumerable<BookDto> ordered = key.ToLowerInvariant() switch
        {
            "series" => desc
                ? items.OrderByDescending(b => b.SeriesTitle, NaturalSortComparer.Instance).ThenByDescending(b => b.Metadata.NumberSort)
                : items.OrderBy(b => b.SeriesTitle, NaturalSortComparer.Instance).ThenBy(b => b.Metadata.NumberSort),
            "metadata.title" or "title" => desc
                ? items.OrderByDescending(b => b.Metadata.Title, NaturalSortComparer.Instance)
                : items.OrderBy(b => b.Metadata.Title, NaturalSortComparer.Instance),
            "name" => desc
                ? items.OrderByDescending(b => b.Name, NaturalSortComparer.Instance)
                : items.OrderBy(b => b.Name, NaturalSortComparer.Instance),
            "createddate" or "created" => desc ? items.OrderByDescending(b => b.Created) : items.OrderBy(b => b.Created),
            "lastmodifieddate" or "lastmodified" => desc ? items.OrderByDescending(b => b.LastModified) : items.OrderBy(s => s.LastModified),
            "filelastmodified" => desc ? items.OrderByDescending(b => b.FileLastModified) : items.OrderBy(b => b.FileLastModified),
            "sizebytes" or "filesize" => desc ? items.OrderByDescending(b => b.SizeBytes) : items.OrderBy(b => b.SizeBytes),
            "readprogress.readdate" or "readdate" => desc
                ? items.OrderByDescending(b => b.ReadProgress?.ReadDate ?? DateTime.MinValue)
                : items.OrderBy(b => b.ReadProgress?.ReadDate ?? DateTime.MaxValue),
            "metadata.releasedate" => desc
                ? items.OrderByDescending(b => b.Metadata.ReleaseDate ?? DateTime.MinValue)
                : items.OrderBy(b => b.Metadata.ReleaseDate ?? DateTime.MaxValue),
            _ => desc
                ? items.OrderByDescending(b => b.Metadata.NumberSort).ThenByDescending(b => b.Name, NaturalSortComparer.Instance)
                : items.OrderBy(b => b.Metadata.NumberSort).ThenBy(b => b.Name, NaturalSortComparer.Instance),
        };

        return ordered.ToList();
    }

    // ─── Jellyfin UserData Sync ─────────────────────────────────────────────

    public void SyncReadProgressToJellyfin(KomgaAuthResult auth, string bookFilePath, bool completed)
    {
        try
        {
            var item = _libraryManager.FindByPath(bookFilePath, isFolder: false);
            if (item is null) return;

            var userData = _userDataManager.GetUserData(auth.JellyfinUser, item);
            if (userData is null) return;

            userData.Played = completed;
            if (completed)
            {
                userData.PlayCount = Math.Max(1, userData.PlayCount);
                userData.LastPlayedDate = DateTime.UtcNow;
            }

            _userDataManager.SaveUserData(
                auth.JellyfinUser,
                item,
                userData,
                UserDataSaveReason.UpdateUserRating,
                CancellationToken.None);
        }
        catch
        {
            // Non-fatal if item isn't indexed as a Jellyfin BaseItem yet
        }
    }
}
