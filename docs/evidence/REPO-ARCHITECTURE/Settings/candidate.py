"""A counterfactual applied only to a newly copied scratch tree by probe.py."""


def apply(scratch):
    folder = scratch / "src" / "AL.Desktop"

    def change(file, old, new):
        path = folder / file
        source = path.read_text(encoding="utf-8")
        if source.count(old) != 1:
            raise RuntimeError(f"Study baseline changed in {file}")
        path.write_text(source.replace(old, new), encoding="utf-8")

    change("SettingsView.cs", "Action<FooterItems>? FooterChanged",
           "Action<FooterItems, bool>? FooterChanged")
    change("SettingsView.cs", """FooterChanged?.Invoke(footerOptions
                .Where(entry => entry.Value.IsChecked != true).Aggregate((FooterItems)0, (mask, entry) => mask | entry.Key));""",
           "FooterChanged?.Invoke(item, check.IsChecked == true);")
    change("TerminalWindow.Settings.cs", """private void ChangeFooter(FooterItems value)
    {
        if (SaveDesktopPreferences(saved => saved with { HiddenFooter = value }))
        {
            foreach (var window in OpenSessionWindows().Append(this).Distinct())""",
           """private void ChangeFooter(FooterItems field, bool visible)
    {
        var value = hiddenFooter;
        if (SaveDesktopPreferences(saved =>
        {
            value = visible ? saved.HiddenFooter & ~field : saved.HiddenFooter | field;
            return saved with { HiddenFooter = value };
        }))
        {
            var windows = Application.Current?.ApplicationLifetime is
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime lifetime
                ? lifetime.Windows.OfType<TerminalWindow>().Where(w => !w.closing)
                : new[] { this };
            foreach (var window in windows)""")
    change("DesktopPreferencesStore.cs", "var preferences = update(Read().Preferences);",
           """var (current, warning) = Read();
        if (warning is not null) throw new InvalidOperationException(warning);
        var preferences = update(current);""")
