using System.Text;

namespace AL.Desktop;

/// <summary>Line comparison of short snapshots. The row cap bounds the LCS table and traceback.</summary>
internal sealed record OutputDifference(int Removed, int Added, string Text)
{
    internal static OutputDifference Compare(string[] before, string[] after)
    {
        if (before.Length > OutputRows.Limit || after.Length > OutputRows.Limit)
            throw new ArgumentOutOfRangeException(nameof(before));

        // Compare long, near-identical lines just once before filling the table.
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        int Id(string value) => ids.TryGetValue(value, out var id) ? id : ids[value] = ids.Count;
        var left = before.Select(Id).ToArray();
        var right = after.Select(Id).ToArray();
        var common = new int[before.Length + 1, after.Length + 1];
        for (var i = before.Length - 1; i >= 0; i--)
            for (var j = after.Length - 1; j >= 0; j--)
                common[i, j] = left[i] == right[j] ? 1 + common[i + 1, j + 1]
                    : Math.Max(common[i + 1, j], common[i, j + 1]);

        const int displayLimit = 64 * 1024;
        var output = new StringBuilder();
        int a = 0, b = 0, removed = 0, added = 0;
        while (a < before.Length || b < after.Length)
        {
            if (a < before.Length && b < after.Length && before[a] == after[b])
            {
                a++;
                b++;
                continue;
            }

            if (output.Length < displayLimit)
                output.Append("@@ -").Append(a + 1).Append(" +").Append(b + 1).AppendLine(" @@");
            while ((a < before.Length || b < after.Length) &&
                (a == before.Length || b == after.Length || before[a] != after[b]))
            {
                if (b == after.Length || a < before.Length && common[a + 1, b] >= common[a, b + 1])
                {
                    removed++;
                    if (output.Length < displayLimit) output.Append("- ").AppendLine(before[a]);
                    a++;
                }
                else
                {
                    added++;
                    if (output.Length < displayLimit) output.Append("+ ").AppendLine(after[b]);
                    b++;
                }
            }
        }
        if (output.Length >= displayLimit) output.AppendLine("… Detailed changes limited to 64K characters.");
        return new(removed, added, output.Length == 0 ? "No differences." : output.ToString());
    }
}
