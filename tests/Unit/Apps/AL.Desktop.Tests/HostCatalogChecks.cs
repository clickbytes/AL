using AL.Desktop;
using AL.Workspaces;

internal static class HostCatalogChecks
{
    internal static void Run()
    {
        var temp = Directory.CreateTempSubdirectory("al-host-catalog-");
        try
        {
            var root = temp.FullName;
            var old = Path.Combine(root, "session-runtime", new string('a', 24));
            var current = Path.Combine(root, "session-runtime", new string('b', 24));
            string Folder(string runtime) => WorkspaceStorage.CatalogFolder(root, runtime);
            WorkspaceCatalogStore Open(string runtime)
            {
                var folder = Directory.CreateDirectory(Folder(runtime));
                return new(Path.Combine(folder.FullName, "workspaces.db"));
            }

            var legacy = new WorkspaceCatalogStore(Path.Combine(root, "workspaces.db"));
            legacy.Create("Before upgrade");
            if (Open(current).List().Count != 0)
                throw new Exception("Unidentified legacy sessions opened on a new host.");

            File.WriteAllText(Path.Combine(root, "legacy-runtime"), old);
            if (Open(old).List().Single().Name != "Before upgrade")
                throw new Exception("The old host lost its mapped catalog.");
            var saved = Open(current).Create("Current");
            var marker = Path.Combine(Folder(current), "last-workspace");
            File.WriteAllText(marker, saved.WorkspaceId.ToString("N"));
            Open(old).Create("Late save");
            File.WriteAllText(Path.Combine(Folder(old), "last-workspace"), Guid.NewGuid().ToString("N"));
            if (Open(current + Path.DirectorySeparatorChar).List().Single() != saved ||
                File.ReadAllText(marker) != saved.WorkspaceId.ToString("N"))
                throw new Exception("An old Desktop window changed the new catalog or startup target.");

            var next = Path.Combine(root, "session-runtime", new string('c', 24));
            if (Open(next).List().Count != 0 || File.Exists(Path.Combine(Folder(next), "last-workspace")))
                throw new Exception("An incompatible upgrade reopened the previous host.");
            Console.WriteLine("PASS host catalog isolation, legacy mapping, late saves and startup selection");
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
