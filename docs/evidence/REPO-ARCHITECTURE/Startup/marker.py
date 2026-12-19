"""Evaluate an explicit marker timestamp in a disposable Desktop build."""


def apply(root):
    path = root / "src/AL.Desktop/TerminalWindow.Startup.cs"
    source = path.read_text(encoding="utf-8")
    start = source.index("            if (File.Exists(path) && new FileInfo(path).Length == 32")
    end = source.index("                store.LatestCompatible(id)", start)
    source = source[:start] + """            if (!File.Exists(path) || new FileInfo(path).Length is not (32 or 55)) return latest;
            var text = File.ReadAllText(path);
            DateTimeOffset savedAt;
            if (text.Length == 32)
                savedAt = File.GetLastWriteTimeUtc(path);
            else if (text.Length == 55 && text.StartsWith("v2|", StringComparison.Ordinal) && text[35] == '|' &&
                long.TryParse(text.AsSpan(36), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out long ticks) &&
                ticks > 0 && ticks <= DateTimeOffset.MaxValue.UtcTicks)
            {
                savedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
                text = text.Substring(3, 32);
            }
            else return latest;
            if (Guid.TryParseExact(text, "N", out var id) && id != Guid.Empty &&
                (latest is null || latest == id || store.List(latest.Value, 1).FirstOrDefault()?.CreatedUtc <= savedAt) &&
""" + source[end:]
    old = 'File.WriteAllText(temp, id.ToString("N"));'
    assert source.count(old) == 1
    source = source.replace(old, '''File.WriteAllText(temp, FormattableString.Invariant($"v2|{id:N}|{MarkerClock().UtcTicks:D19}"));''')
    before = "    private static void RememberWorkspace(Guid id)"
    assert source.count(before) == 1
    source = source.replace(before, """    internal static Func<DateTimeOffset> MarkerClock = () => DateTimeOffset.UtcNow;

""" + before)
    path.write_text(source, encoding="utf-8")
