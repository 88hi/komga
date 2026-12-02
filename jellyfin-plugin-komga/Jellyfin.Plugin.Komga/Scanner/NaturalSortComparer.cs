using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Komga.Scanner;

public sealed class NaturalSortComparer : IComparer<string>
{
    public static readonly NaturalSortComparer Instance = new();

    private static readonly Regex TokenRegex = new(@"(\d+|\D+)", RegexOptions.Compiled);

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        var mx = TokenRegex.Matches(x);
        var my = TokenRegex.Matches(y);
        var count = Math.Min(mx.Count, my.Count);

        for (var i = 0; i < count; i++)
        {
            var tx = mx[i].Value;
            var ty = my[i].Value;

            if (long.TryParse(tx, NumberStyles.None, CultureInfo.InvariantCulture, out var nx)
                && long.TryParse(ty, NumberStyles.None, CultureInfo.InvariantCulture, out var ny))
            {
                var cmp = nx.CompareTo(ny);
                if (cmp != 0) return cmp;
            }
            else
            {
                var cmp = string.Compare(tx, ty, StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;
            }
        }

        return mx.Count.CompareTo(my.Count);
    }
}
