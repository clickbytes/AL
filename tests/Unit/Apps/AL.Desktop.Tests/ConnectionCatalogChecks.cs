using AL.Desktop;

internal static class ConnectionCatalogChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-catalog-");
        try
        {
            var store = ConnectionProfileStore.Open(root.FullName);
            var ssh = new ConnectionProfile(Guid.NewGuid(), "Build", ConnectionProtocol.Ssh, "build");
            var rdp = new ConnectionProfile(Guid.NewGuid(), "Desktop", ConnectionProtocol.Rdp, "desktop");
            Parallel.Invoke(() => store.Create(ssh), () => store.Create(rdp));
            var renamed = ssh with { Name = "Build server" };
            store.Update(ssh, renamed);
            ExpectRefused(() => store.Delete(ssh.Id, ssh));
            if (!store.List().Contains(renamed) || !store.Delete(rdp.Id, rdp))
                throw new InvalidOperationException("Concurrent catalog edits lost an entry.");
            var file = Path.Combine(root.FullName, "profiles.json");
            foreach (var invalid in new[] { "{", """{"Version":999,"Profiles":[]}""" })
            {
                File.WriteAllText(file, invalid);
                ExpectRefused(() => store.Create(rdp));
                if (File.ReadAllText(file) != invalid)
                    throw new InvalidOperationException("Invalid catalog was overwritten.");
            }
        }
        finally { root.Delete(recursive: true); }
    }

    private static void ExpectRefused(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Expected catalog write refusal.");
    }
}
