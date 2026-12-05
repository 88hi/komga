using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.Komga.Models;

public class ClaimStatusDto
{
    public bool IsClaimed { get; set; } = true;
}

public class AgeRestrictionDto
{
    public int Age { get; set; }
    public string Restriction { get; set; } = "NONE";
}

public class UserDto
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = new();
    public bool SharedAllLibraries { get; set; } = true;
    public List<string> SharedLibrariesIds { get; set; } = new();
    public List<string> LabelsAllow { get; set; } = new();
    public List<string> LabelsExclude { get; set; } = new();
    public AgeRestrictionDto? AgeRestriction { get; set; }
}

public class LibraryDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Root { get; set; } = string.Empty;
    public List<string> Roots { get; set; } = new();
    public int ScanDepth { get; set; } = 1;
    public string PosterMode { get; set; } = "FIRST_BOOK";
    public string ReadingMode { get; set; } = "FOLLOW_GLOBAL";
    public bool Unavailable { get; set; }
    public bool ScanForceModifiedTime { get; set; }
    public bool ScanOnStartup { get; set; }
    public string ScanInterval { get; set; } = "HOURLY";
    public bool ScanCbx { get; set; } = true;
    public bool ScanPdf { get; set; }
    public bool ScanEpub { get; set; }
    public List<string> ScanDirectoryExclusions { get; set; } = new();
    public bool RepairExtensions { get; set; }
    public bool ConvertToCbz { get; set; }
    public bool EmptyTrashAfterScan { get; set; }
    public string SeriesCover { get; set; } = "FIRST";
    public bool HashFiles { get; set; } = true;
    public bool HashPages { get; set; }
    public bool HashKoreader { get; set; }
    public bool AnalyzeDimensions { get; set; } = true;
    public bool ImportComicInfoBook { get; set; } = true;
    public bool ImportComicInfoSeries { get; set; } = true;
    public bool ImportComicInfoCollection { get; set; }
    public bool ImportComicInfoReadList { get; set; }
    public bool ImportComicInfoSeriesAppendVolume { get; set; }
    public bool ImportEpubBook { get; set; }
    public bool ImportEpubSeries { get; set; }
    public bool ImportMylarSeries { get; set; }
    public bool ImportLocalArtwork { get; set; } = true;
    public bool ImportBarcodeIsbn { get; set; }
    public string? OneshotsDirectory { get; set; }
}

public class AlternateTitleDto
{
    public string Label { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}

public class WebLinkDto
{
    public string Label { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

public class AuthorDto
{
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}

public class NotableEntityDto
{
    public string Kind { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class SeriesMetadataDto
{
    public string Status { get; set; } = "ONGOING";
    public bool StatusLock { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool TitleLock { get; set; }
    public string TitleSort { get; set; } = string.Empty;
    public bool TitleSortLock { get; set; }
    public string Summary { get; set; } = string.Empty;
    public bool SummaryLock { get; set; }
    public string ReadingDirection { get; set; } = string.Empty;
    public bool ReadingDirectionLock { get; set; }
    public string Publisher { get; set; } = string.Empty;
    public bool PublisherLock { get; set; }
    public int? AgeRating { get; set; }
    public bool AgeRatingLock { get; set; }
    public string Language { get; set; } = string.Empty;
    public bool LanguageLock { get; set; }
    public List<string> Genres { get; set; } = new();
    public bool GenresLock { get; set; }
    public List<string> Tags { get; set; } = new();
    public bool TagsLock { get; set; }
    public int? TotalBookCount { get; set; }
    public bool TotalBookCountLock { get; set; }
    public List<string> SharingLabels { get; set; } = new();
    public bool SharingLabelsLock { get; set; }
    public List<WebLinkDto> Links { get; set; } = new();
    public bool LinksLock { get; set; }
    public List<AlternateTitleDto> AlternateTitles { get; set; } = new();
    public bool AlternateTitlesLock { get; set; }
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
}

public class BookMetadataAggregationDto
{
    public List<AuthorDto> Authors { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public DateTime? ReleaseDate { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string SummaryNumber { get; set; } = string.Empty;
    public List<NotableEntityDto> NotableEntities { get; set; } = new();
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
}

public class SeriesDto
{
    public string Id { get; set; } = string.Empty;
    public string LibraryId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
    public DateTime FileLastModified { get; set; }
    public int BooksCount { get; set; }
    public int BooksReadCount { get; set; }
    public int BooksUnreadCount { get; set; }
    public int BooksInProgressCount { get; set; }
    public SeriesMetadataDto Metadata { get; set; } = new();
    public BookMetadataAggregationDto BooksMetadata { get; set; } = new();
    public bool Deleted { get; set; }
    public bool Oneshot { get; set; }
}

public class MediaDto
{
    public string Status { get; set; } = "READY";
    public string MediaType { get; set; } = "application/zip";
    public int PagesCount { get; set; }
    public string Comment { get; set; } = string.Empty;
    public bool EpubDivinaCompatible { get; set; }
    public bool EpubIsKepub { get; set; }
    public string MediaProfile { get; set; } = "DIVINA";
}

public class BookMetadataDto
{
    public string Title { get; set; } = string.Empty;
    public bool TitleLock { get; set; }
    public string Summary { get; set; } = string.Empty;
    public bool SummaryLock { get; set; }
    public string Number { get; set; } = string.Empty;
    public bool NumberLock { get; set; }
    public float NumberSort { get; set; }
    public bool NumberSortLock { get; set; }
    public DateTime? ReleaseDate { get; set; }
    public bool ReleaseDateLock { get; set; }
    public List<AuthorDto> Authors { get; set; } = new();
    public bool AuthorsLock { get; set; }
    public List<string> Tags { get; set; } = new();
    public bool TagsLock { get; set; }
    public string Isbn { get; set; } = string.Empty;
    public bool IsbnLock { get; set; }
    public List<WebLinkDto> Links { get; set; } = new();
    public bool LinksLock { get; set; }
    public List<NotableEntityDto> NotableEntities { get; set; } = new();
    public bool NotableEntitiesLock { get; set; }
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
}

public class ReadProgressDto
{
    public int Page { get; set; }
    public bool Completed { get; set; }
    public DateTime ReadDate { get; set; }
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
    public string DeviceId { get; set; } = "jellyfin-web";
    public string DeviceName { get; set; } = "Jellyfin Web";
}

public class BookDto
{
    public string Id { get; set; } = string.Empty;
    public string SeriesId { get; set; } = string.Empty;
    public string SeriesTitle { get; set; } = string.Empty;
    public string LibraryId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public int Number { get; set; }
    public DateTime Created { get; set; }
    public DateTime LastModified { get; set; }
    public DateTime FileLastModified { get; set; }
    public long SizeBytes { get; set; }
    public string Size { get; set; } = "0 B";
    public MediaDto Media { get; set; } = new();
    public BookMetadataDto Metadata { get; set; } = new();
    public ReadProgressDto? ReadProgress { get; set; }
    public bool Deleted { get; set; }
    public string FileHash { get; set; } = string.Empty;
    public bool Oneshot { get; set; }
}

public class PageDto
{
    public int Number { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string MediaType { get; set; } = "image/jpeg";
    public int? Width { get; set; }
    public int? Height { get; set; }
    public long? SizeBytes { get; set; }
    public string Size { get; set; } = "0 B";
}

public class CollectionDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Ordered { get; set; }
    public List<string> SeriesIds { get; set; } = new();
    public DateTime CreatedDate { get; set; }
    public DateTime LastModifiedDate { get; set; }
    public bool Filtered { get; set; }
    public string LibraryId { get; set; } = string.Empty;
}

public class CollectionCreationDto
{
    public string Name { get; set; } = string.Empty;
    public bool Ordered { get; set; }
    public List<string> SeriesIds { get; set; } = new();
}

public class CollectionUpdateDto
{
    public string? Name { get; set; }
    public bool? Ordered { get; set; }
    public List<string>? SeriesIds { get; set; }
}

public class ReadListDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public bool Ordered { get; set; } = true;
    public List<string> BookIds { get; set; } = new();
    public DateTime CreatedDate { get; set; }
    public DateTime LastModifiedDate { get; set; }
    public bool Filtered { get; set; }
    public string LibraryId { get; set; } = string.Empty;
}

public class ReadListCreationDto
{
    public string Name { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public bool Ordered { get; set; } = true;
    public List<string> BookIds { get; set; } = new();
}

public class ReadListUpdateDto
{
    public string? Name { get; set; }
    public string? Summary { get; set; }
    public bool? Ordered { get; set; }
    public List<string>? BookIds { get; set; }
}

public class ReadProgressUpdateDto
{
    public int? Page { get; set; }
    public bool? Completed { get; set; }
}

public class ThumbnailBookDto
{
    public string Id { get; set; } = string.Empty;
    public string BookId { get; set; } = string.Empty;
    public string Type { get; set; } = "GENERATED";
    public bool Selected { get; set; }
    public string MediaType { get; set; } = "image/jpeg";
    public long FileSize { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public class ThumbnailSeriesDto
{
    public string Id { get; set; } = string.Empty;
    public string SeriesId { get; set; } = string.Empty;
    public string Type { get; set; } = "GENERATED";
    public bool Selected { get; set; }
    public string MediaType { get; set; } = "image/jpeg";
    public long FileSize { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public class ThumbnailSeriesCollectionDto
{
    public string Id { get; set; } = string.Empty;
    public string CollectionId { get; set; } = string.Empty;
    public string Type { get; set; } = "GENERATED";
    public bool Selected { get; set; }
    public string MediaType { get; set; } = "image/jpeg";
    public long FileSize { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public class ThumbnailReadListDto
{
    public string Id { get; set; } = string.Empty;
    public string ReadListId { get; set; } = string.Empty;
    public string Type { get; set; } = "GENERATED";
    public bool Selected { get; set; }
    public string MediaType { get; set; } = "image/jpeg";
    public long FileSize { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public class GroupCountDto
{
    public string Group { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class SortObjectDto
{
    public bool Empty { get; set; }
    public bool Sorted { get; set; }
    public bool Unsorted { get; set; }
}

public class PageableObjectDto
{
    public long Offset { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public bool Paged { get; set; } = true;
    public bool Unpaged { get; set; }
    public SortObjectDto Sort { get; set; } = new();
}

public class PageDto<T>
{
    public List<T> Content { get; set; } = new();
    public bool Empty { get; set; }
    public bool First { get; set; }
    public bool Last { get; set; }
    public int Number { get; set; }
    public int NumberOfElements { get; set; }
    public int Size { get; set; }
    public long TotalElements { get; set; }
    public int TotalPages { get; set; }
    public PageableObjectDto Pageable { get; set; } = new();
    public SortObjectDto Sort { get; set; } = new();

    public static PageDto<T> FromList(IReadOnlyList<T> allItems, int page, int size, bool unpaged = false)
    {
        if (unpaged || size <= 0)
        {
            var list = allItems.ToList();
            return new PageDto<T>
            {
                Content = list,
                Empty = list.Count == 0,
                First = true,
                Last = true,
                Number = 0,
                NumberOfElements = list.Count,
                Size = list.Count == 0 ? 20 : list.Count,
                TotalElements = list.Count,
                TotalPages = list.Count == 0 ? 0 : 1,
                Pageable = new PageableObjectDto
                {
                    Offset = 0,
                    PageNumber = 0,
                    PageSize = list.Count == 0 ? 20 : list.Count,
                    Paged = !unpaged,
                    Unpaged = unpaged,
                    Sort = new SortObjectDto { Sorted = true }
                },
                Sort = new SortObjectDto { Sorted = true }
            };
        }

        page = Math.Max(0, page);
        var total = allItems.Count;
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)size);
        var slice = allItems.Skip(page * size).Take(size).ToList();

        return new PageDto<T>
        {
            Content = slice,
            Empty = slice.Count == 0,
            First = page == 0,
            Last = totalPages == 0 || page >= totalPages - 1,
            Number = page,
            NumberOfElements = slice.Count,
            Size = size,
            TotalElements = total,
            TotalPages = totalPages,
            Pageable = new PageableObjectDto
            {
                Offset = (long)page * size,
                PageNumber = page,
                PageSize = size,
                Paged = true,
                Unpaged = false,
                Sort = new SortObjectDto { Sorted = true }
            },
            Sort = new SortObjectDto { Sorted = true }
        };
    }
}

public class SearchRequestDto
{
    public JsonElement? Condition { get; set; }
    public string? FullTextSearch { get; set; }
}

public class SeriesMetadataUpdateDto
{
    public string? Status { get; set; }
    public bool? StatusLock { get; set; }
    public string? Title { get; set; }
    public bool? TitleLock { get; set; }
    public string? TitleSort { get; set; }
    public bool? TitleSortLock { get; set; }
    public string? Summary { get; set; }
    public bool? SummaryLock { get; set; }
    public string? ReadingDirection { get; set; }
    public bool? ReadingDirectionLock { get; set; }
    public string? Publisher { get; set; }
    public bool? PublisherLock { get; set; }
    public int? AgeRating { get; set; }
    public bool? AgeRatingLock { get; set; }
    public string? Language { get; set; }
    public bool? LanguageLock { get; set; }
    public List<string>? Genres { get; set; }
    public bool? GenresLock { get; set; }
    public List<string>? Tags { get; set; }
    public bool? TagsLock { get; set; }
    public int? TotalBookCount { get; set; }
    public bool? TotalBookCountLock { get; set; }
    public List<string>? SharingLabels { get; set; }
    public bool? SharingLabelsLock { get; set; }
    public List<WebLinkDto>? Links { get; set; }
    public bool? LinksLock { get; set; }
    public List<AlternateTitleDto>? AlternateTitles { get; set; }
    public bool? AlternateTitlesLock { get; set; }
}

public class BookMetadataUpdateDto
{
    public string? Title { get; set; }
    public bool? TitleLock { get; set; }
    public string? Summary { get; set; }
    public bool? SummaryLock { get; set; }
    public string? Number { get; set; }
    public bool? NumberLock { get; set; }
    public float? NumberSort { get; set; }
    public bool? NumberSortLock { get; set; }
    public DateTime? ReleaseDate { get; set; }
    public bool? ReleaseDateLock { get; set; }
    public List<AuthorDto>? Authors { get; set; }
    public bool? AuthorsLock { get; set; }
    public List<string>? Tags { get; set; }
    public bool? TagsLock { get; set; }
    public string? Isbn { get; set; }
    public bool? IsbnLock { get; set; }
    public List<WebLinkDto>? Links { get; set; }
    public bool? LinksLock { get; set; }
}

public class ClientSettingDto
{
    public string Value { get; set; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AllowUnauthorized { get; set; }
}

public class ClientSettingUserUpdateDto
{
    public string Value { get; set; } = string.Empty;
}

public class ClientSettingGlobalUpdateDto
{
    public string Value { get; set; } = string.Empty;
    public bool AllowUnauthorized { get; set; }
}

public class TachiyomiReadProgressUpdateDto
{
    public int LastBookRead { get; set; }
    public float? LastBookNumberSortRead { get; set; }
}

public class LibraryCreationDto
{
    public string Name { get; set; } = string.Empty;
    public string? Root { get; set; }
    public List<string>? Roots { get; set; }
    public int? ScanDepth { get; set; }
    public string? PosterMode { get; set; }
    public string? ReadingMode { get; set; }
}

public class LibraryUpdateDto
{
    public string? Name { get; set; }
    public string? Root { get; set; }
    public List<string>? Roots { get; set; }
    public int? ScanDepth { get; set; }
    public string? PosterMode { get; set; }
    public string? ReadingMode { get; set; }
}

public class LibraryReorderDto
{
    public List<string> LibraryIds { get; set; } = new();
}

public class DirectoryRequestDto
{
    public string? Path { get; set; }
    public bool ShowFiles { get; set; }
}

public class PathDto
{
    public string Type { get; set; } = "directory";
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
}

public class DirectoryListingDto
{
    public string? Parent { get; set; }
    public List<PathDto> Directories { get; set; } = new();
    public List<PathDto> Files { get; set; } = new();
}
