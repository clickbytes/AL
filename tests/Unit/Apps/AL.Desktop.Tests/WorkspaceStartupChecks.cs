using AL.Desktop;

internal static class WorkspaceStartupChecks
{
    internal static void Run()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var remembered = new DateTimeOffset(2025, 6, 12, 14, 30, 0, TimeSpan.FromHours(2)).AddTicks(123);
        var marker = new LastWorkspaceMarker(a, remembered);
        CheckMarker(marker, b);
        Require(WorkspaceStartup.Resolve(enabled: false) == new WorkspaceStartup(WorkspaceStartupAction.Disabled, null),
            "disabled startup");
        Require(WorkspaceStartup.Choose(null, null, null, _ => throw new Exception("Unexpected lookup")) ==
            new WorkspaceStartup(WorkspaceStartupAction.NoHistory, null), "no startup history");
        Require(WorkspaceStartup.Choose(a, remembered, null, id => id == a) ==
            new WorkspaceStartup(WorkspaceStartupAction.Resume, a), "latest workspace with a layout resumes");
        Require(WorkspaceStartup.Choose(null, null, marker, _ => false) ==
            new WorkspaceStartup(WorkspaceStartupAction.Recover, a), "marker without a saved layout needs recovery");
        foreach (var time in new[] { remembered.AddTicks(-1), remembered })
            Require(WorkspaceStartup.Choose(b, time, marker, id => id == a) ==
                new WorkspaceStartup(WorkspaceStartupAction.Resume, a), "marker wins over an older or equally recent snapshot");

        var probes = new List<Guid>();
        var decision = WorkspaceStartup.Choose(b, remembered.AddTicks(1), marker, id =>
        {
            probes.Add(id);
            return id == a;
        });
        Require(decision == new WorkspaceStartup(WorkspaceStartupAction.Recover, b) && probes.SequenceEqual(new[] { b }),
            "a latest workspace B without a readable layout must not silently open workspace A");
        Console.WriteLine("PASS last workspace marker, startup selection and workspace-specific recovery");
    }

    private static void CheckMarker(LastWorkspaceMarker marker, Guid other)
    {
        var folder = Directory.CreateTempSubdirectory("al-last-workspace-");
        try
        {
            var path = Path.Combine(folder.FullName, "last-workspace");
            Require(LastWorkspaceMarker.Read(path) is null, "missing marker");
            marker.Write(path);
            var encoded = FormattableString.Invariant($"{marker.WorkspaceId:N}|{marker.RememberedUtc.UtcTicks:D19}");
            Require(File.ReadAllText(path) == encoded, "the marker holds the workspace and its UTC ticks");
            File.SetLastWriteTimeUtc(path, marker.RememberedUtc.UtcDateTime.AddDays(1));
            Require(LastWorkspaceMarker.Read(path) == marker, "UTC ticks survive a metadata change");
            new LastWorkspaceMarker(other, marker.RememberedUtc.AddTicks(-1)).Write(path);
            Require(LastWorkspaceMarker.Read(path) == marker, "late flush cannot overwrite a newer close");
            var next = new LastWorkspaceMarker(other, marker.RememberedUtc.AddTicks(1));
            next.Write(path);
            Require(LastWorkspaceMarker.Read(path) == next, "newer close replaces the earlier marker");

            foreach (var broken in new[]
            {
                marker.WorkspaceId.ToString("N"), "v2|" + encoded, encoded[..^1], encoded + "0",
                $"{Guid.Empty:N}|{encoded[33..]}", encoded[..33] + new string('0', 19),
                encoded[..33] + "4000000000000000000", encoded[..^1] + "x", encoded.Replace('|', ' ')
            })
            {
                File.WriteAllText(path, broken);
                Require(LastWorkspaceMarker.Read(path) is null, "invalid marker rejected");
            }
        }
        finally { folder.Delete(recursive: true); }
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
