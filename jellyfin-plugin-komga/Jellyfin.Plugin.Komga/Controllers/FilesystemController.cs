using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Models;
using Jellyfin.Plugin.Komga.Scanner;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Komga.Controllers;

public class FilesystemController : KomgaControllerBase
{
    public FilesystemController(KomgaAuthService authService) : base(authService)
    {
    }

    [HttpPost("komga/api/v1/filesystem")]
    public async Task<IActionResult> GetDirectoryListing([FromBody] DirectoryRequestDto? request)
    {
        var (_, err) = await RequireAuthAsync(requireAdmin: true).ConfigureAwait(false);
        if (err is not null) return err;

        var requestedPath = request?.Path?.Trim() ?? string.Empty;
        var showFiles = request?.ShowFiles ?? false;

        try
        {
            return Ok(ListPath(requestedPath, showFiles));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    internal static DirectoryListingDto ListPath(string requestedPath, bool showFiles)
    {
        if (string.IsNullOrWhiteSpace(requestedPath))
        {
            var roots = new List<PathDto>();
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady && drive.DriveType != DriveType.Network) continue;
                    var rootDir = drive.RootDirectory.FullName;
                    var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                        ? rootDir
                        : $"{rootDir} ({drive.VolumeLabel})";
                    roots.Add(new PathDto
                    {
                        Type = "directory",
                        Name = label,
                        Path = rootDir,
                    });
                }
            }
            catch
            {
            }

            if (roots.Count == 0 && Directory.Exists("/"))
            {
                foreach (var dir in Directory.EnumerateDirectories("/").OrderBy(d => d, NaturalSortComparer.Instance))
                {
                    roots.Add(new PathDto
                    {
                        Type = "directory",
                        Name = Path.GetFileName(dir),
                        Path = dir,
                    });
                }
            }

            return new DirectoryListingDto
            {
                Parent = null,
                Directories = roots,
                Files = new List<PathDto>(),
            };
        }

        var full = Path.GetFullPath(requestedPath);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException($"目录不存在: {full}");
        }

        var parentInfo = Directory.GetParent(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        // On Windows drive roots (e.g. C:\), parentInfo is null -> set Parent = "" so UI lets user navigate back to drive list
        var parentPath = parentInfo?.FullName ?? string.Empty;

        var dirs = new List<PathDto>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(full).OrderBy(d => d, NaturalSortComparer.Instance))
            {
                var name = Path.GetFileName(dir);
                if (string.IsNullOrWhiteSpace(name)) continue;
                dirs.Add(new PathDto
                {
                    Type = "directory",
                    Name = name,
                    Path = dir,
                });
            }
        }
        catch
        {
        }

        var files = new List<PathDto>();
        if (showFiles)
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(full).OrderBy(f => f, NaturalSortComparer.Instance))
                {
                    files.Add(new PathDto
                    {
                        Type = "file",
                        Name = Path.GetFileName(f),
                        Path = f,
                    });
                }
            }
            catch
            {
            }
        }

        return new DirectoryListingDto
        {
            Parent = parentPath,
            Directories = dirs,
            Files = files,
        };
    }
}
