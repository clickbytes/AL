namespace AL.Desktop;

/// <summary>
/// What the parts of a window are built from. Only <see cref="WindowParts"/> sees it as a whole: a part takes the
/// members that it needs, one by one.
/// </summary>
internal sealed record WindowContext
{
    // What a part says and asks.
    internal required IDialogs Dialogs { get; init; }
    internal required IToolPicker Picker { get; init; }
    internal required INotices Notices { get; init; }
    internal required IActivity Activity { get; init; }

    // What the window shows.
    internal required WorkspaceToolHost Pages { get; init; }
    internal required SidePanels Sides { get; init; }
    internal required IPanes Panes { get; init; }
    internal required IActivePane Active { get; init; }
    internal required INavigator Navigator { get; init; }
    internal required IScreenOpener Opener { get; init; }
    internal required IOpenWindows Windows { get; init; }
    internal required IWindowPlace Place { get; init; }
    internal required IWindowFactory NewWindows { get; init; }
    internal ScreenNames ScreenNames { get; init; } = new();
    internal required WorkspaceTabs Screens { get; init; }

    /// <summary>The chosen screen and a count that every change of the view raises. Only code that changes screens or
    /// panes takes it.</summary>
    internal required WindowNavigationState Navigation { get; init; }

    internal required PaneIdentities Identities { get; init; }
    internal required ILayoutSaver Layout { get; init; }
    internal required IRedraw Redraw { get; init; }

    // How it looks and behaves.
    internal required ThemeBrushes Brushes { get; init; }
    internal required WindowTheme Theme { get; init; }
    internal required SettingsPresenter Settings { get; init; }
    internal required LaunchDefaults Defaults { get; init; }

    // Whether it can take work now.
    internal required ICommandRunner Commands { get; init; }
    internal required WindowPhases Phases { get; init; }
    internal required InputScopes Input { get; init; }
    internal required IWindowLife Life { get; init; }

    /// <summary>The user session that the window belongs to.</summary>
    internal required WorkspaceContext Workspace { get; init; }

    /// <summary>The connection of the window to the session host, which shows no terminal itself.</summary>
    internal required SessionController Host { get; init; }

    /// <summary>What all windows of the process share. A part takes the one service that it needs.</summary>
    internal required AppServices Services { get; init; }
}
