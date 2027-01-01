using AL.Desktop;

internal static class SettingsSearchChecks
{
    internal static void Run()
    {
        var catalog = SettingsFieldCatalog.Catalog;
        if (catalog.Select(entry => entry.Target.FieldId).Distinct(StringComparer.Ordinal).Count() != catalog.Count)
            throw new InvalidOperationException("Settings search field IDs must be unique.");
        if (catalog.Any(entry => string.IsNullOrWhiteSpace(entry.Label) || string.IsNullOrWhiteSpace(entry.Breadcrumb) ||
                                 string.IsNullOrWhiteSpace(entry.Target.PageId) || string.IsNullOrWhiteSpace(entry.Target.FieldId)))
            throw new InvalidOperationException("Every settings search entry needs a label, breadcrumb and field target.");

        var terminalFont = SettingsFieldCatalog.Find("terminal font").First();
        if (terminalFont.Target.FieldId != "appearance.terminalFont")
            throw new InvalidOperationException("An exact terminal font label must rank ahead of related font and size fields.");
        if (!SettingsFieldCatalog.Find("terminal size").Any(entry => entry.Target.FieldId == "terminal.textSize"))
            throw new InvalidOperationException("Multi-term settings search lost the terminal text size field.");
        foreach (var query in new[] { "startup", "reopen", "start" })
            if (!SettingsFieldCatalog.Find(query).Any(entry => entry.Target == new SettingsTarget("sessions", "sessions.startup")))
                throw new InvalidOperationException($"Settings search for '{query}' lost the startup choice.");
        foreach (var (query, field) in new[] { ("admission domain", "sessions.domain"), ("DIP", "terminal.textSize"),
                     ("effects", "appearance.effects"), ("limit group", "sessions.domain") })
            if (!SettingsFieldCatalog.Find(query).Any(entry => entry.Target.FieldId == field))
                throw new InvalidOperationException($"Settings search for '{query}' lost {field}.");
        if (SettingsFieldCatalog.Find("no-such-setting").Count != 0)
            throw new InvalidOperationException("A no-results settings search returned a field.");
        var keys = ShortcutSelection.Default.With("pane.zoom",
            new KeyChord(Avalonia.Input.Key.F, Avalonia.Input.KeyModifiers.Alt));
        if (!SettingsFieldCatalog.Find("alt+f", keys).Any(entry =>
                entry.Target is { FieldId: "keyboard.shortcuts", Filter: "alt+f" }))
            throw new InvalidOperationException("Dynamic keyboard aliases are not searchable.");

        var expectedPalette = catalog.Where(entry => entry.Target.FieldId is not
            ("appearance.theme" or "sessions.shell" or "sessions.customShell" or "sessions.domain" or "keyboard.shortcuts") &&
            entry.Target.PageId != "features" && !entry.Target.FieldId!.EndsWith(".reset", StringComparison.Ordinal)).ToArray();
        if (!SettingsFieldCatalog.PaletteCatalog.SequenceEqual(expectedPalette) ||
            SettingsFieldCatalog.PaletteCatalog.Select(entry => entry.CommandId).Distinct(StringComparer.Ordinal).Count() != expectedPalette.Length ||
            SettingsFieldCatalog.PaletteCatalog.Any(entry => entry.Target.FieldId is null))
            throw new InvalidOperationException("Settings palette IDs and targets must map uniquely to the shared catalog.");

    }
}
