namespace AL.Desktop;

internal sealed record SettingsPresentation(string Theme, string DefaultTheme, string Shell, string Domain,
    string Shortcuts, string? Notice, FooterItems HiddenFooter,
    string KeyboardIndex = "", int TerminalFontSize = TerminalMetrics.DefaultFontSize,
    string? UiFamily = null, string? TerminalFamily = null, bool? ReducedEffects = null,
    bool IsDirty = false, string WindowTheme = "Carbon", bool CtrlWheelZoom = true,
    int DefaultTerminalCpuBasisPoints = AL.Session.Contracts.TerminalResourceSnapshot.DefaultCpuBasisPoints, bool ShowResourceGraphs = false,
    ResourceHeaderMode ResourceHeader = ResourceHeaderMode.ValuesAndCharts, bool LoadShellProfile = false,
    bool ShellProfileUnsupported = false, string CustomShell = "Not set", bool FlashOnAgentAttention = true);

// Failed saves keep the last confirmed settings. Font and footer defaults propagate to other windows.
internal sealed class SettingsPresenter(Func<DesktopPreferencesStore> open)
{
    private DesktopPreferencesStore? preferenceStore;
    internal string? Notice { get; private set; }
    internal string PreferredTheme => Current.Theme;
    internal FooterItems HiddenFooter => Current.HiddenFooter;
    internal int TerminalFontSize => Current.TerminalFontSize ?? TerminalMetrics.DefaultFontSize;
    internal DesktopPreferences Current { get; private set; } = DesktopPreferences.Default;
    private readonly SettingsEdits edits = new();
    private string? pendingWindowTheme;
    private bool useSelectionForNewWindows;
    private string committedWindowTheme = DesktopPreferences.Default.Theme;
    internal string WindowTheme => pendingWindowTheme ?? committedWindowTheme;
    internal bool HasPreferenceChanges => edits.Any;
    internal bool HasPendingChanges => edits.Any || pendingWindowTheme is not null;

    internal void AcceptAppearance(DesktopPreferences preferences) => Current = preferences;

    internal ShortcutSelection? ReadShortcuts()
    {
        try
        {
            preferenceStore ??= open();
            var (saved, message) = preferenceStore.Read();
            Notice = message;
            return message is null ? ShortcutSelection.From(saved) : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = "Keyboard shortcuts could not be read. Existing settings are unchanged.";
            return null;
        }
    }

    internal DesktopPreferences Load()
    {
        var saved = DesktopPreferences.Default;
        try
        {
            preferenceStore = open();
            (saved, Notice) = preferenceStore.Read();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = "Desktop preferences could not be read. Using defaults.";
        }

        Current = saved;
        committedWindowTheme = saved.Theme;
        DiscardDraft();
        return saved;
    }

    internal void StageField(SettingsTarget target, object? value)
    {
        if (target.FieldId is not { } field) throw new ArgumentException("Expected a field target.", nameof(target));
        if (field == "appearance.theme")
        {
            var name = value is TerminalTheme theme ? theme.Name : (string?)value;
            if (!TerminalTheme.All.Any(item => item.Name == name)) throw new ArgumentException("Unknown theme.", nameof(value));
            pendingWindowTheme = name == committedWindowTheme ? null : name;
            if (useSelectionForNewWindows) edits.Stage("appearance.defaultTheme", true, Current, WindowTheme);
        }
        else
        {
            if (field == "appearance.defaultTheme") useSelectionForNewWindows = value is true;
            edits.Stage(field, value, Current, WindowTheme);
        }
    }

    internal bool ApplyDraft()
    {
        if (edits.Any && Commit(edits.ApplyTo) is null) return false;
        committedWindowTheme = WindowTheme;
        DiscardDraft();
        return true;
    }

    internal void DiscardDraft()
    {
        edits.Clear();
        pendingWindowTheme = null;
        useSelectionForNewWindows = false;
    }

    internal DesktopPreferences? Commit(Func<DesktopPreferences, DesktopPreferences> update)
    {
        try
        {
            preferenceStore ??= open();
            var committed = preferenceStore.Update(update);
            Current = committed;
            Notice = null;
            return committed;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = failure is InvalidOperationException ? failure.Message :
                "Desktop preferences could not be saved. Existing settings are unchanged.";
            return null;
        }
    }

    internal bool MakeDefault(string name) => Commit(current => current with { Theme = name }) is not null;

    internal FooterItems? ChangeFooter(FooterItems field, bool visible) =>
        Commit(saved => saved.WithFooterVisibility(field, visible))?.HiddenFooter;

    internal void AcceptFooter(FooterItems value) => Current = Current with { HiddenFooter = value };

    internal SettingsPresentation Present(TerminalTheme current, string? shell, string? domain,
        string commandsShortcut, string paletteShortcut, IReadOnlyList<string> availableShells,
        bool userProfileSupported = true)
    {
        var unavailable = shell is not null && availableShells.Count > 0 &&
            !availableShells.Contains(shell, StringComparer.OrdinalIgnoreCase);
        committedWindowTheme = current.Name;
        var draft = edits.ApplyTo(Current);
        return new(WindowTheme, draft.Theme,
            shell is null ? "Automatic" : unavailable ? $"{ShellName(shell)} (unavailable)" : ShellName(shell),
            domain ?? "Automatic (local)", $"{commandsShortcut} / {paletteShortcut}", Notice,
            draft.HiddenFooter, TerminalFontSize: draft.TerminalFontSize ?? TerminalMetrics.DefaultFontSize,
            UiFamily: draft.UiFamily, TerminalFamily: draft.TerminalFamily, ReducedEffects: draft.ReducedEffects,
            IsDirty: HasPendingChanges, WindowTheme: WindowTheme, CtrlWheelZoom: draft.CtrlWheelZoom,
            DefaultTerminalCpuBasisPoints: draft.DefaultTerminalCpuBasisPoints, ShowResourceGraphs: draft.ShowResourceGraphs,
            ResourceHeader: draft.ResourceHeader, LoadShellProfile: draft.LoadShellProfile,
            ShellProfileUnsupported: availableShells.Count > 0 && !userProfileSupported,
            CustomShell: draft.CustomShell?.ExecutablePath ?? "Not set",
            FlashOnAgentAttention: draft.FlashOnAgentAttention != false);
    }

    private string ShellName(string shell) =>
        shell == AL.Session.Contracts.KnownShells.Custom && Current.CustomShell is { } custom
            ? custom.FileName : WorkspaceStyle.ProfileLabel(shell);
}
