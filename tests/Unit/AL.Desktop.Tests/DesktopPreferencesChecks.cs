using AL.Desktop;
using Avalonia.Input;

internal static class DesktopPreferencesChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("al-desktop-preferences-");
        try
        {
            var path = Path.Combine(folder.FullName, "preferences.json");
            var firstWindow = new DesktopPreferencesStore(path);
            Require(firstWindow.Read() == (DesktopPreferences.Default, null), "missing settings use the defaults");
            firstWindow.Update(current => current with { Theme = "Midnight", Shell = "cmd" });
            var secondWindow = new DesktopPreferencesStore(path);
            secondWindow.Update(current => current with { Domain = "research", CommandsShortcut = null });
            var restarted = new DesktopPreferencesStore(path);
            var desired = DesktopPreferences.Default with
            {
                Theme = "Midnight", Shell = "cmd", Domain = "research", CommandsShortcut = null
            };
            Require(restarted.Read() == (desired, null), "restart keeps preferences edited by two windows");

            try
            {
                firstWindow.Update(current => current with { CommandsShortcut = Key.P });
                throw new Exception("Conflicting shortcut was saved.");
            }
            catch (InvalidOperationException) { }
            Require(restarted.Read() == (desired, null), "a rejected shortcut leaves the previous copy intact");

            using (new FileStream(path + ".lock", FileMode.Open, FileAccess.Write, FileShare.None))
            {
                try
                {
                    secondWindow.Update(current => current with { Shell = "pwsh" });
                    throw new Exception("A competing writer bypassed the preference lock.");
                }
                catch (IOException) { }
            }
            Require(restarted.Read() == (desired, null), "a failed write leaves the previous copy intact");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    secondWindow.Update(current => current with { Theme = "Paper" });
                    throw new Exception("A replacement while the preferences file was in use succeeded.");
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
            }
            Require(restarted.Read() == (desired, null), "a failed replacement keeps the last committed preferences");
            Require(!Directory.EnumerateFiles(folder.FullName, "*.tmp").Any(), "a failed save cleans its temporary copy");

            foreach (var broken in new[] { "{", "{}",
                """{"Version":2,"Theme":"Carbon","CommandsShortcut":null,"PaletteShortcut":null}""" })
            {
                File.WriteAllText(path, broken);
                var (fallback, message) = restarted.Read();
                Require(fallback == DesktopPreferences.Default && message is not null,
                    "damaged or unsupported settings use the defaults with a notice");
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
        Console.WriteLine("Desktop preferences tests passed.");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
