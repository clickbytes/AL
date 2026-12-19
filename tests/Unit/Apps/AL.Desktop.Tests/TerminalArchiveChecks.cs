using System.Text;
using AL.Desktop;
using AL.Session.Contracts;

internal static class TerminalArchiveChecks
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("al-archive-");
        try
        {
            var clock = new Clock();
            var store = new TerminalArchiveStore(folder.FullName, clock);
            var id = Guid.NewGuid();
            var marker = "sensitive-" + Guid.NewGuid().ToString("N");
            var frame = new TerminalFrame(0, 100, 1, 0, 0, false, false, false,
                [new TerminalRun(0, 0, marker, 1, 0)], ["before\u001b"]);
            var text = TerminalArchiveMaintenance.Capture(frame);
            if (!text.EndsWith(marker) || text.Contains('\u001b')) throw new InvalidOperationException("Screen text");
            store.Save(id, text);
            var file = folder.GetFiles("*.al-history").Single();
            if (File.ReadAllBytes(file.FullName).AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker)) >= 0 ||
                store.Read(id)?.Text != text) throw new InvalidOperationException("Protected archive round trip");
            var other = Guid.NewGuid();
            var copied = Path.Combine(folder.FullName, $"{other:N}.al-history");
            File.Copy(file.FullName, copied);
            try { store.Read(other); throw new InvalidOperationException("Wrong workspace accepted"); }
            catch (InvalidDataException) { }
            store.Delete(other);
            clock.Now = clock.Now.AddHours(24);
            if (store.Read(id) is not null || File.Exists(file.FullName)) throw new InvalidOperationException("Expired archive");
            for (var i = 0; i < 33; i++)
            {
                store.Save(Guid.NewGuid(), "archive");
                clock.Now = clock.Now.AddMinutes(1);
            }
            if (folder.GetFiles("*.al-history").Length != 32) throw new InvalidOperationException("Archive quota");
            clock.Now = clock.Now.AddDays(1);
            store.PurgeExpired();
            if (folder.GetFiles("*.al-history").Length != 0) throw new InvalidOperationException("Archive purge");
            Console.WriteLine("PASS opt-in archive DPAPI, session identity, retention, count and deletion");
        }
        finally { folder.Delete(true); }
    }
}
