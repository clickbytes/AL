using AL.Discovery;
using static Fixture;

internal static class PackagedExecutableChecks
{
    private const string Nested =
        @"node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe";
    private const string Hoisted = @"node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe";
    private static readonly string[] Layouts = [Nested, Hoisted];

    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        Fixture.Run("al-packaged-", root =>
        {
            CheckLayouts(root);
            CheckRefusals(root);
            CheckJunctions(root);
        });
        Console.WriteLine("PASS packaged executable layouts, leftovers, escapes and redirected paths");
    }

    private static CliCandidate Wrapper(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "codex.cmd");
        File.WriteAllText(path, "@exit /b 1\r\n");
        return CliDiscovery.ManualCandidate("codex", path)!;
    }

    private static void CheckLayouts(string root)
    {
        var folder = Path.Combine(root, "npm prefix");
        var wrapper = Wrapper(folder);
        Native(Path.Combine(folder, Hoisted.Replace(@"@openai\codex-win32-x64", @"@openai\.codex-AbCd1234")));
        Check(PackagedExecutableResolver.Resolve(wrapper, Layouts) is null, "leftover folder ignored and native file missing");

        var hoisted = Native(Path.Combine(folder, Hoisted));
        var found = PackagedExecutableResolver.Resolve(wrapper, Layouts);
        Check(found is { ProviderId: "codex", Source: CliSource.Manual, CanRequestApproval: true } &&
            found.FullPath == hoisted, "hoisted layout");
        Check(CliDiscovery.PrepareApproval(found, [], []) is not null, "resolved file can be reviewed");

        var nested = Native(Path.Combine(folder, Nested));
        Check(PackagedExecutableResolver.Resolve(wrapper, Layouts)?.FullPath == nested, "nested layout comes first");

        File.WriteAllText(nested, "not an executable");
        Check(PackagedExecutableResolver.Resolve(wrapper, Layouts) is { } invalid && invalid.FullPath == nested &&
            CliDiscovery.PrepareApproval(invalid, [], []) is null, "non-PE file is not approvable and has no substitute");
    }

    private static void CheckRefusals(string root)
    {
        var folder = Path.Combine(root, "escape", "prefix");
        var wrapper = Wrapper(folder);
        var outside = Native(Path.Combine(root, "escape", "codex.exe"));
        var inside = Native(Path.Combine(folder, "codex.exe"));
        foreach (var path in (string[])[@"..\codex.exe", @"node_modules\..\..\codex.exe", "../codex.exe", @".. \codex.exe",
            outside, inside, @"\codex.exe", "C:codex.exe", ""])
            Check(PackagedExecutableResolver.Resolve(wrapper, ["codex.exe", path]) is null, $"refused path '{path}'");
        Check(PackagedExecutableResolver.Resolve(CliDiscovery.ManualCandidate("codex", inside)!, ["codex.exe"]) is null,
            "only a wrapper is resolved");
    }

    private static void CheckJunctions(string root)
    {
        var elsewhere = Path.Combine(root, "elsewhere");
        Native(Path.Combine(elsewhere, Path.GetRelativePath("node_modules", Hoisted)));
        var folder = Path.Combine(root, "redirected");
        var wrapper = Wrapper(folder);
        var link = Path.Combine(folder, "node_modules");
        Junction(link, elsewhere);
        Check(PackagedExecutableResolver.Resolve(wrapper, Layouts) is null, "junction leading outside the package");

        var linkedFolder = Path.Combine(root, "linked prefix");
        Junction(linkedFolder, folder);
        var aliased = CliDiscovery.ManualCandidate("codex", Path.Combine(linkedFolder, "codex.cmd"))!;
        Check(aliased.FileKind == CliFileKind.ReparseAlias && PackagedExecutableResolver.Resolve(aliased, Layouts) is null,
            "wrapper behind a junction");
        Directory.Delete(linkedFolder);
        Directory.Delete(link);
    }
}
