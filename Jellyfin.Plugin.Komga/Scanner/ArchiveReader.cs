using System.IO.Compression;
using Jellyfin.Plugin.Komga.Models;
using SharpCompress.Archives;
using SkiaSharp;

namespace Jellyfin.Plugin.Komga.Scanner;

public sealed class ArchiveAnalysisResult
{
    public string MediaType { get; init; } = "application/zip";
    public List<PageDto> Pages { get; init; } = new();
    public ComicInfoMetadata? ComicInfo { get; init; }
}

public static class ArchiveReader
{
    private static readonly HashSet<string> SupportedArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cbz", ".zip", ".cbr", ".rar", ".cb7", ".7z"
    };

    private static readonly HashSet<string> SupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    public static bool IsSupportedArchive(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedArchiveExtensions.Contains(ext);
    }

    public static string GetArchiveMediaType(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".cbz" or ".zip" => "application/zip",
            ".cbr" or ".rar" => "application/x-rar-compressed",
            ".cb7" or ".7z" => "application/x-7z-compressed",
            _ => "application/octet-stream"
        };
    }

    public static string GetImageMediaType(string entryName)
    {
        var ext = Path.GetExtension(entryName).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            _ => "application/octet-stream"
        };
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0.##} KiB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.##} MiB";
        double gb = mb / 1024.0;
        return $"{gb:0.##} GiB";
    }

    private static bool IsImageEntry(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var fileName = Path.GetFileName(key);
        if (string.IsNullOrWhiteSpace(fileName) || fileName.StartsWith('.')) return false;
        if (key.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase)) return false;
        return SupportedImageExtensions.Contains(Path.GetExtension(fileName));
    }

    private static (int? Width, int? Height) IdentifyDimensions(Stream stream)
    {
        try
        {
            using var managed = new SKManagedStream(stream, disposeManagedStream: false);
            using var codec = SKCodec.Create(managed);
            if (codec is null) return (null, null);
            var info = codec.Info;
            return info.Width > 0 && info.Height > 0 ? (info.Width, info.Height) : (null, null);
        }
        catch
        {
            return (null, null);
        }
    }

    public static byte[]? ReadFirstImageBytes(string filePath)
    {
        if (!File.Exists(filePath)) return null;

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is ".cbz" or ".zip")
        {
            using var fs = File.OpenRead(filePath);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
            var firstEntry = zip.Entries
                .Where(e => e.Length > 0 && IsImageEntry(e.FullName))
                .OrderBy(e => e.FullName, NaturalSortComparer.Instance)
                .FirstOrDefault();
            if (firstEntry is null) return null;

            using var s = firstEntry.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        using var archive = ArchiveFactory.OpenArchive(filePath);
        var entry = archive.Entries
            .Where(e => !e.IsDirectory && e.Size > 0 && IsImageEntry(e.Key))
            .OrderBy(e => e.Key ?? string.Empty, NaturalSortComparer.Instance)
            .FirstOrDefault();
        if (entry is null) return null;

        using var es = entry.OpenEntryStream();
        using var ems = new MemoryStream();
        es.CopyTo(ems);
        return ems.ToArray();
    }

    public static ArchiveAnalysisResult Analyze(string filePath, bool analyzeDimensions = true)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is ".cbz" or ".zip")
        {
            return AnalyzeZip(filePath, analyzeDimensions);
        }

        return AnalyzeSharpCompress(filePath, analyzeDimensions);
    }

    private static ArchiveAnalysisResult AnalyzeZip(string filePath, bool analyzeDimensions)
    {
        using var fs = File.OpenRead(filePath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);

        ComicInfoMetadata? comicInfo = null;
        var comicInfoEntry = zip.Entries.FirstOrDefault(e =>
            string.Equals(Path.GetFileName(e.FullName), "ComicInfo.xml", StringComparison.OrdinalIgnoreCase));
        if (comicInfoEntry is not null)
        {
            using var xmlStream = comicInfoEntry.Open();
            comicInfo = ComicInfoParser.Parse(xmlStream);
        }

        var imageEntries = zip.Entries
            .Where(e => e.Length > 0 && IsImageEntry(e.FullName))
            .OrderBy(e => e.FullName, NaturalSortComparer.Instance)
            .ToList();

        var pages = new List<PageDto>(imageEntries.Count);
        for (var i = 0; i < imageEntries.Count; i++)
        {
            var entry = imageEntries[i];
            int? width = null;
            int? height = null;

            if (analyzeDimensions)
            {
                using var stream = entry.Open();
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                (width, height) = IdentifyDimensions(ms);
            }

            pages.Add(new PageDto
            {
                Number = i + 1,
                FileName = entry.FullName,
                MediaType = GetImageMediaType(entry.FullName),
                Width = width,
                Height = height,
                SizeBytes = entry.Length,
                Size = FormatSize(entry.Length),
            });
        }

        return new ArchiveAnalysisResult
        {
            MediaType = GetArchiveMediaType(filePath),
            Pages = pages,
            ComicInfo = comicInfo,
        };
    }

    private static ArchiveAnalysisResult AnalyzeSharpCompress(string filePath, bool analyzeDimensions)
    {
        using var archive = ArchiveFactory.OpenArchive(filePath);

        ComicInfoMetadata? comicInfo = null;
        var comicInfoEntry = archive.Entries.FirstOrDefault(e =>
            !e.IsDirectory && string.Equals(Path.GetFileName(e.Key), "ComicInfo.xml", StringComparison.OrdinalIgnoreCase));
        if (comicInfoEntry is not null)
        {
            using var xmlStream = comicInfoEntry.OpenEntryStream();
            comicInfo = ComicInfoParser.Parse(xmlStream);
        }

        var imageEntries = archive.Entries
            .Where(e => !e.IsDirectory && IsImageEntry(e.Key))
            .OrderBy(e => e.Key!, NaturalSortComparer.Instance)
            .ToList();

        var pages = new List<PageDto>(imageEntries.Count);
        for (var i = 0; i < imageEntries.Count; i++)
        {
            var entry = imageEntries[i];
            int? width = null;
            int? height = null;

            if (analyzeDimensions)
            {
                using var stream = entry.OpenEntryStream();
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                (width, height) = IdentifyDimensions(ms);
            }

            pages.Add(new PageDto
            {
                Number = i + 1,
                FileName = entry.Key ?? $"page_{i + 1}",
                MediaType = GetImageMediaType(entry.Key ?? string.Empty),
                Width = width,
                Height = height,
                SizeBytes = entry.Size,
                Size = FormatSize(entry.Size),
            });
        }

        return new ArchiveAnalysisResult
        {
            MediaType = GetArchiveMediaType(filePath),
            Pages = pages,
            ComicInfo = comicInfo,
        };
    }

    public static byte[]? ReadPageBytes(string filePath, string entryFileName)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is ".cbz" or ".zip")
        {
            using var fs = File.OpenRead(filePath);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
            var entry = zip.GetEntry(entryFileName)
                ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, entryFileName, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return null;

            using var stream = entry.Open();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }

        using var archive = ArchiveFactory.OpenArchive(filePath);
        var archiveEntry = archive.Entries.FirstOrDefault(e =>
            !e.IsDirectory && string.Equals(e.Key, entryFileName, StringComparison.OrdinalIgnoreCase));
        if (archiveEntry is null) return null;

        using var entryStream = archiveEntry.OpenEntryStream();
        using var outMs = new MemoryStream();
        entryStream.CopyTo(outMs);
        return outMs.ToArray();
    }

    public static (byte[] JpegBytes, int Width, int Height)? GenerateThumbnail(byte[] sourceImageBytes, int maxHeight = 600)
    {
        try
        {
            using var original = SKBitmap.Decode(sourceImageBytes);
            if (original is null || original.Width <= 0 || original.Height <= 0) return null;

            SKBitmap target = original;
            SKBitmap? resized = null;
            if (original.Height > maxHeight)
            {
                var ratio = (double)maxHeight / original.Height;
                var targetWidth = Math.Max(1, (int)Math.Round(original.Width * ratio));
                resized = original.Resize(new SKImageInfo(targetWidth, maxHeight), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                if (resized is not null)
                {
                    target = resized;
                }
            }

            try
            {
                using var image = SKImage.FromBitmap(target);
                using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
                return (data.ToArray(), target.Width, target.Height);
            }
            finally
            {
                resized?.Dispose();
            }
        }
        catch
        {
            return null;
        }
    }

    public static (byte[] Bytes, string MediaType)? ConvertImage(byte[] sourceImageBytes, string format)
    {
        try
        {
            var fmt = format.Trim().ToLowerInvariant();
            var (skFormat, mediaType, quality) = fmt switch
            {
                "png" => (SKEncodedImageFormat.Png, "image/png", 100),
                "jpeg" or "jpg" => (SKEncodedImageFormat.Jpeg, "image/jpeg", 90),
                "webp" => (SKEncodedImageFormat.Webp, "image/webp", 90),
                _ => (SKEncodedImageFormat.Png, "image/png", 100),
            };

            using var bmp = SKBitmap.Decode(sourceImageBytes);
            if (bmp is null || bmp.Width <= 0 || bmp.Height <= 0) return null;

            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(skFormat, quality);
            return (data.ToArray(), mediaType);
        }
        catch
        {
            return null;
        }
    }
}
