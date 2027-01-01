using AL.Discovery;
using static Fixture;

internal static class ScanChecks
{
    internal static void Run()
    {
        var root = TestFolder.Create("al-discovery-");
        {
            var before = root.CreateSubdirectory("first tools").FullName;
            var after = root.CreateSubdirectory("second tools").FullName;
            var marker = Path.Combine(root.FullName, "executed.txt");
            var wrapper = Path.Combine(before, "gemini.cmd");
            File.WriteAllText(wrapper, $"@echo unexpected > \"{marker}\"\r\n");
            var fixture = Path.Combine(Environment.SystemDirectory, "where.exe");
            var candidatePath = Path.Combine(before, "codex.exe");
            var secondPath = Path.Combine(after, "codex.exe");
            File.Copy(fixture, candidatePath);
            File.Copy(fixture, secondPath);
            File.WriteAllText(Path.Combine(before, "claude.exe"), "not an executable");
            var ignored = Path.Combine(before, "unknown.exe");
            File.Copy(fixture, ignored);
            string[] extensions = [".EXE", ".CMD", ".PS1", ".EXE", "../bad"];
            string[] path = ["", ".", "C:relative", "\\\\example.invalid\\share", $"\"{before}\"", before, after];

            var found = CliDiscovery.Scan(path, extensions);
            Check(found.Count == 4 && found.Where(item => item.ProviderId == "codex").Select(item => item.FullPath).SequenceEqual([candidatePath, secondPath]),
                "list side-by-side paths, deduplicate PATH entries and skip unknown executable names");
            var candidate = found.Single(item => item.FullPath == candidatePath);
            Check(candidate is { HostEnvironment: "windows-local", Source: CliSource.Path, PathIndex: 4, ExtensionIndex: 0 }, "PATH provenance");
            var script = found.Single(item => item.FullPath == wrapper);
            Check(!script.CanRequestApproval && script.FileKind == CliFileKind.Wrapper &&
                CliDiscovery.PrepareApproval(script, path, extensions) is null && !File.Exists(marker), "wrapper is never invoked or approvable");
            Check(CliDiscovery.PrepareApproval(found.Single(item => item.ProviderId == "claude"), path, extensions) is null,
                "malformed executable is not approvable");

            var proposed = CliDiscovery.PrepareApproval(candidate, path, extensions);
            Check(proposed is { Identity.Sha256.Length: 64 }, "explicit identity capture before approval");
            var approved = CliDiscovery.Approve(proposed, path, extensions);
            Check(approved is not null && CliDiscovery.IsApproved(approved, path, extensions), "unchanged file can be explicitly approved");
            Check(!CliDiscovery.IsApproved(approved, [after, .. path], extensions) &&
                !CliDiscovery.IsApproved(approved, path, [".CMD", ".EXE"]), "PATH/PATHEXT provenance change invalidates approval");

            var stamp = File.GetLastWriteTimeUtc(candidatePath);
            using (var file = File.Open(candidatePath, FileMode.Open, FileAccess.ReadWrite))
            {
                file.Position = file.Length - 1;
                int previous = file.ReadByte();
                file.Position--;
                file.WriteByte((byte)(previous ^ 1));
            }
            File.SetLastWriteTimeUtc(candidatePath, stamp);
            Check(!CliDiscovery.IsApproved(approved, path, extensions) && CliDiscovery.Approve(proposed, path, extensions) is null,
                "same-size changed executable with identical timestamp invalidates approval and pending consent");

            var manual = CliDiscovery.ManualCandidate("generic", ignored);
            Check(manual is { Source: CliSource.Manual, PathIndex: null }, "manual selection is distinct from PATH");
            var manualSnapshot = CliDiscovery.PrepareApproval(manual, [], []);
            Check(manualSnapshot is not null, "capture manually registered identity");
            var registered = CliDiscovery.Approve(manualSnapshot, [], []);
            Check(registered is not null && CliDiscovery.IsApproved(registered, path, extensions), "manual path has independent provenance");
            File.Delete(ignored);
            Check(!CliDiscovery.IsApproved(registered, path, extensions), "removal invalidates manual registration");

            var alias = Path.Combine(after, "gemini.exe");
            try { File.CreateSymbolicLink(alias, secondPath); }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            if (File.Exists(alias))
            {
                var link = CliDiscovery.Scan(path, extensions).Single(item => item.FullPath == alias);
                Check(link.FileKind == CliFileKind.ReparseAlias && CliDiscovery.PrepareApproval(link, path, extensions) is null,
                    "reparse alias is detection-only");
            }
            else Console.WriteLine("NOT RUN reparse fixture requires Windows symbolic link creation privilege.");

            // A file in a linked folder is an alias too, and the junction needs no privilege.
            var linked = Path.Combine(root.FullName, "linked tools");
            Junction.Create(linked, Path.GetDirectoryName(secondPath)!);
            var aliased = CliDiscovery.Scan([linked], extensions).Single(item => item.FullPath == Path.Combine(linked, Path.GetFileName(secondPath)));
            Check(aliased.FileKind == CliFileKind.ReparseAlias && CliDiscovery.PrepareApproval(aliased, [linked], extensions) is null,
                "a file behind a linked folder is detection-only");
            Directory.Delete(linked);

            Check(CliDiscovery.Scan(Enumerable.Repeat(".", CliDiscovery.MaximumPathEntries).Append(before), extensions).Count == 0 &&
                CliDiscovery.Scan([before], Enumerable.Repeat(".bad", CliDiscovery.MaximumPathExtensions).Append(".EXE")).Count == 0,
                "discovery reads bounded inputs");
            Check(!File.Exists(marker), "no candidate or wrapper was invoked");
            Console.WriteLine("PASS bounded Windows discovery, explicit approval, and content/source invalidation");
        }
        root.Remove();
    }

    /// <summary>Says what this computer has. It proves only that a scan of the real PATH ends.</summary>
    internal static void Local()
    {
        var local = CliDiscovery.Scan((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'),
            (Environment.GetEnvironmentVariable("PATHEXT") ?? "").Split(';'));
        Console.WriteLine($"LOCAL detected {local.Count} candidates without execution: " +
            string.Join(", ", local.GroupBy(item => item.ProviderId).Select(group => $"{group.Key}={group.Count()}")));
    }
}
