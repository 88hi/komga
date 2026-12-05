using System.Globalization;
using System.Xml.Linq;
using Jellyfin.Plugin.Komga.Models;

namespace Jellyfin.Plugin.Komga.Scanner;

public sealed class ComicInfoMetadata
{
    public string? Title { get; set; }
    public string? Series { get; set; }
    public string? Number { get; set; }
    public float? NumberSort { get; set; }
    public string? Summary { get; set; }
    public DateTime? ReleaseDate { get; set; }
    public string? Publisher { get; set; }
    public string? LanguageIso { get; set; }
    public int? AgeRating { get; set; }
    public int? Count { get; set; }
    public List<string> Genres { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public List<AuthorDto> Authors { get; set; } = new();
    public List<WebLinkDto> Links { get; set; } = new();
}

public static class ComicInfoParser
{
    public static ComicInfoMetadata? Parse(Stream xmlStream)
    {
        try
        {
            var doc = XDocument.Load(xmlStream);
            var root = doc.Root;
            if (root is null) return null;

            string? Val(string name)
            {
                var el = root.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
                var v = el?.Value?.Trim();
                return string.IsNullOrEmpty(v) ? null : v;
            }

            var meta = new ComicInfoMetadata
            {
                Title = Val("Title"),
                Series = Val("Series"),
                Number = Val("Number"),
                Summary = Val("Summary"),
                Publisher = Val("Publisher"),
                LanguageIso = Val("LanguageISO"),
            };

            if (meta.Number is not null && float.TryParse(meta.Number, NumberStyles.Float, CultureInfo.InvariantCulture, out var numSort))
            {
                meta.NumberSort = numSort;
            }

            if (int.TryParse(Val("Count"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0)
            {
                meta.Count = count;
            }

            if (int.TryParse(Val("Year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var year) && year >= 1900 && year <= 2100)
            {
                var month = int.TryParse(Val("Month"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m is >= 1 and <= 12 ? m : 1;
                var day = int.TryParse(Val("Day"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d is >= 1 and <= 31 ? d : 1;
                try
                {
                    meta.ReleaseDate = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
                }
                catch
                {
                    meta.ReleaseDate = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                }
            }

            var genresRaw = Val("Genre");
            if (genresRaw is not null)
            {
                meta.Genres = genresRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            var tagsRaw = Val("Tags");
            if (tagsRaw is not null)
            {
                meta.Tags = tagsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            AddAuthors(meta.Authors, Val("Writer"), "writer");
            AddAuthors(meta.Authors, Val("Penciller"), "penciller");
            AddAuthors(meta.Authors, Val("Inker"), "inker");
            AddAuthors(meta.Authors, Val("Colorist"), "colorist");
            AddAuthors(meta.Authors, Val("Letterer"), "letterer");
            AddAuthors(meta.Authors, Val("CoverArtist"), "cover");
            AddAuthors(meta.Authors, Val("Editor"), "editor");
            AddAuthors(meta.Authors, Val("Translator"), "translator");

            var web = Val("Web");
            if (web is not null && Uri.TryCreate(web, UriKind.Absolute, out _))
            {
                meta.Links.Add(new WebLinkDto { Label = "Web", Url = web });
            }

            meta.AgeRating = ParseAgeRating(Val("AgeRating"));
            return meta;
        }
        catch
        {
            return null;
        }
    }

    private static void AddAuthors(List<AuthorDto> list, string? raw, string role)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        foreach (var name in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!list.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase) && a.Role == role))
            {
                list.Add(new AuthorDto { Name = name, Role = role });
            }
        }
    }

    private static int? ParseAgeRating(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric))
        {
            return numeric;
        }

        return raw.ToLowerInvariant() switch
        {
            "everyone" or "g" or "kids to adults" => 0,
            "early childhood" => 3,
            "everyone 10+" => 10,
            "pg" or "teen" => 13,
            "mature 17+" or "r18+" or "adults only 18+" or "x18+" => 18,
            "m" or "mature" or "ma15+" => 15,
            _ => null
        };
    }
}
