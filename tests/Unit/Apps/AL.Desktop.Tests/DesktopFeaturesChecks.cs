using System.Text.Json;
using AL.Desktop;
using Avalonia.Input;

internal static class DesktopFeaturesChecks
{
    internal static void Run()
    {
        CheckFields();
        CheckShortcuts();
        var directory = Directory.CreateTempSubdirectory("al-desktop-features-");
        try
        {
            CheckStore(Path.Combine(directory.FullName, "preferences.json"));
        }
        catch
        {
            Console.Error.WriteLine($"Feature preferences left in {directory.FullName}");
            throw;
        }
        directory.Delete(recursive: true);
        Console.WriteLine("PASS feature defaults, search, shortcuts, independent changes and reset");
    }

    private static void CheckFields()
    {
        var defaults = DesktopPreferences.Default;
        var features = Enum.GetValues<DesktopFeature>();
        Require(SettingsNavigation.IndexOf("features") >= 0 && FeatureOption.All.Count == features.Length,
            "The Features page must offer each optional tool.");
        foreach (var feature in features)
        {
            var option = FeatureOption.All.Single(item => item.Feature == feature);
            Require(defaults.IsEnabled(feature), $"{option.Label} should be available by default.");
            var disabled = SettingsChange.For(option.FieldId, false)(defaults);
            Require(!disabled.IsEnabled(feature) && features.All(other => other == feature || disabled.IsEnabled(other)),
                $"Turning off {option.Label} changed another tool.");
            Require(SettingsChange.For(option.FieldId, true)(disabled) == defaults,
                $"Turning {option.Label} back on must remove its override.");
            Require(SettingsFieldCatalog.Find(option.Label, ShortcutSelection.Default, disabled.Features)
                .Any(hit => hit.Target == new SettingsTarget("features", option.FieldId)),
                $"{option.Label} must remain discoverable when turned off.");
        }
        Require(SettingsFieldCatalog.Find("quick look").Any(hit => hit.Target.FieldId == "features.files"),
            "Quick Look must lead to the Files switch.");
        Require(SettingsFieldCatalog.Find("microphone").Any(hit => hit.Target.FieldId == "features.stt"),
            "Microphone must lead to the STT switch.");
        Require(!SettingsFieldCatalog.PaletteCatalog.Any(hit => hit.Target.PageId == "features"),
            "The command palette needs a single entry for Features.");
        Require(!(defaults with { Features = new((DesktopFeature)int.MinValue) }).IsValid(),
            "Invalid disabled feature flags should not be stored.");
    }

    private static void CheckShortcuts()
    {
        var keys = ShortcutSelection.Default.With(WorkspaceActionIds.AskAssistant, new KeyChord(Key.J, KeyModifiers.Alt));
        var all = DesktopPreferences.Default.Features;
        foreach (var action in ShortcutCatalog.Actions)
        {
            var feature = action.Id switch
            {
                WorkspaceActionIds.AskAssistant => DesktopFeature.AskAl,
                WorkspaceActionIds.Files => DesktopFeature.Files,
                WorkspaceActionIds.SpeechToText => DesktopFeature.Stt,
                _ => (DesktopFeature?)null
            };
            if (feature is { } optional)
                Require(action.IsAvailable(all) && !action.IsAvailable(all.With(optional, false)),
                    $"{action.Title} should follow its tool in the keyboard list.");
        }
        var hidden = all.With(DesktopFeature.AskAl, false);
        var query = keys.Text(WorkspaceActionIds.AskAssistant);
        bool FindsKeys(DesktopFeatures features) => SettingsFieldCatalog.Find(query, keys, features)
            .Any(hit => hit.Target is { FieldId: "keyboard.shortcuts", Filter: not null });
        Require(FindsKeys(default) && !FindsKeys(hidden) && FindsKeys(hidden.With(DesktopFeature.AskAl, true)),
            "Search should hide an unavailable shortcut and reveal the same keys when enabled.");
        Require(ShortcutCatalog.Find(WorkspaceActionIds.Files, null)!.IsAvailable(hidden),
            "An unrelated shortcut should still be available.");
    }

    private static void CheckStore(string path)
    {
        var store = new DesktopPreferencesStore(path);
        var preferences = store.Update(current => current with { CopyOnSelect = true });
        using (var original = JsonDocument.Parse(File.ReadAllBytes(path)))
            Require(!original.RootElement.TryGetProperty(nameof(DesktopPreferences.Features), out _),
                "A save without opt-outs should not add a feature override.");
        var first = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        var second = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        Require(first.Load() == preferences && second.Load() == preferences && preferences.IsEnabled(DesktopFeature.AskAl),
            "Existing preferences with no feature field should enable Ask AL.");
        Require(first.Save(new("features", "features.stt"), false) &&
            second.Save(new("features", "features.ask-al"), false), "Two windows should save independent edits.");

        var reopened = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        var stored = reopened.Load();
        Require(!stored.IsEnabled(DesktopFeature.Stt) && !stored.IsEnabled(DesktopFeature.AskAl) &&
            stored.CopyOnSelect && reopened.Present(TerminalTheme.All.First(), false, ShortcutSelection.Default).Features == stored.Features,
            "Feature choices must survive reopening and appear in Settings.");

        using (new FileStream(path + ".lock", FileMode.Open, FileAccess.Write, FileShare.None))
            Require(!reopened.Save(new("features", "features.ask-al"), true) && reopened.Current == stored,
                "A failed save must keep the last confirmed choices.");
        Require(reopened.Save(new("features", "features.ask-al"), true) &&
            reopened.Current.IsEnabled(DesktopFeature.AskAl) && !reopened.Current.IsEnabled(DesktopFeature.Stt),
            "Text questions must work with speech turned off.");
        Require(reopened.Commit(SettingsPageReset.For("features")!.Patch) == preferences &&
            store.Read() == (preferences, null), "Reset should restore the tools and preserve other preferences.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
