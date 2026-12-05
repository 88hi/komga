using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Models;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class ReferentialController : KomgaControllerBase
{
    private readonly KomgaQueryService _query;

    public ReferentialController(KomgaAuthService authService, KomgaQueryService query) : base(authService)
    {
        _query = query;
    }

    [HttpGet("komga/api/v2/genres")]
    [HttpGet("komga/api/v1/genres")]
    public async Task<IActionResult> GetGenres()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var genres = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .SelectMany(s => s.Metadata.Genres)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(genres);
    }

    [HttpGet("komga/api/v2/tags")]
    [HttpGet("komga/api/v1/tags")]
    [HttpGet("komga/api/v1/tags/series")]
    [HttpGet("komga/api/v1/tags/book")]
    public async Task<IActionResult> GetTags()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var tags = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .SelectMany(s => s.Metadata.Tags.Concat(s.BooksMetadata.Tags))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(tags);
    }

    [HttpGet("komga/api/v2/publishers")]
    [HttpGet("komga/api/v1/publishers")]
    public async Task<IActionResult> GetPublishers()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var pubs = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Select(s => s.Metadata.Publisher)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(pubs);
    }

    [HttpGet("komga/api/v2/languages")]
    [HttpGet("komga/api/v1/languages")]
    public async Task<IActionResult> GetLanguages()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var langs = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Select(s => s.Metadata.Language)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(langs);
    }

    [HttpGet("komga/api/v2/age-ratings")]
    [HttpGet("komga/api/v1/age-ratings")]
    public async Task<IActionResult> GetAgeRatings()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var ages = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Where(s => s.Metadata.AgeRating.HasValue)
            .Select(s => s.Metadata.AgeRating!.Value.ToString())
            .Distinct()
            .OrderBy(x => int.Parse(x))
            .ToList();
        return Ok(ages);
    }

    [HttpGet("komga/api/v2/sharing-labels")]
    [HttpGet("komga/api/v1/sharing-labels")]
    public async Task<IActionResult> GetSharingLabels()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var labels = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .SelectMany(s => s.Metadata.SharingLabels)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(labels);
    }

    [HttpGet("komga/api/v2/series/release-years")]
    [HttpGet("komga/api/v1/series/release-years")]
    public async Task<IActionResult> GetReleaseYears()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        var years = _query.GetAllVisibleSeries(auth!)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .Where(s => s.BooksMetadata.ReleaseDate.HasValue)
            .Select(s => s.BooksMetadata.ReleaseDate!.Value.Year.ToString())
            .Distinct()
            .OrderByDescending(x => x)
            .ToList();
        return Ok(years);
    }

    [HttpGet("komga/api/v1/authors")]
    public async Task<IActionResult> GetAuthorsV1([FromQuery] string? search = null, [FromQuery] string? role = null)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var authors = QueryAuthors(auth!, search, role);
        return Ok(authors);
    }

    [HttpGet("komga/api/v2/authors")]
    public async Task<IActionResult> GetAuthors([FromQuery] string? search = null, [FromQuery] string? role = null)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var (page, size, unpaged) = ExtractPaging(Request.Query);
        var authors = QueryAuthors(auth!, search, role);
        return Ok(PageDto<AuthorDto>.FromList(authors, page, size, unpaged));
    }

    private List<AuthorDto> QueryAuthors(KomgaAuthResult auth, string? search, string? role)
    {
        var libIds = ExtractQueryStringList(Request.Query, "library_id");
        return _query.GetAllVisibleSeries(auth)
            .Where(s => libIds.Count == 0 || libIds.Contains(s.LibraryId, StringComparer.OrdinalIgnoreCase))
            .SelectMany(s => s.BooksMetadata.Authors)
            .Where(a => string.IsNullOrWhiteSpace(search) || a.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(a => string.IsNullOrWhiteSpace(role) || string.Equals(a.Role, role, StringComparison.OrdinalIgnoreCase))
            .GroupBy(a => (a.Name.ToLowerInvariant(), a.Role.ToLowerInvariant()))
            .Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    [HttpGet("komga/api/v2/authors/names")]
    public async Task<IActionResult> GetAuthorNames([FromQuery] string? search = null)
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var names = _query.GetAllVisibleSeries(auth!)
            .SelectMany(s => s.BooksMetadata.Authors)
            .Select(a => a.Name)
            .Where(n => string.IsNullOrWhiteSpace(search) || n.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(names);
    }

    [HttpGet("komga/api/v2/authors/roles")]
    public async Task<IActionResult> GetAuthorRoles()
    {
        var (auth, err) = await RequireAuthAsync().ConfigureAwait(false);
        if (err is not null) return err;

        var roles = _query.GetAllVisibleSeries(auth!)
            .SelectMany(s => s.BooksMetadata.Authors)
            .Select(a => a.Role)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(roles);
    }

    [HttpGet("komga/api/v3/notable-entities")]
    public IActionResult GetNotableEntities() => Ok(PageDto<NotableEntityDto>.FromList(Array.Empty<NotableEntityDto>(), 0, 20));

    [HttpGet("komga/api/v3/notable-entities/kinds")]
    public IActionResult GetNotableEntityKinds() => Ok(Array.Empty<string>());

    [HttpGet("komga/api/v3/notable-entities/names")]
    public IActionResult GetNotableEntityNames() => Ok(Array.Empty<string>());
}
