namespace AL.Desktop;

/// <summary>
/// What the parts of a window are built from. Only <see cref="WindowParts"/> sees it as a whole: a part takes the
/// members that it needs, one by one.
/// </summary>
internal sealed record WindowContext
{
    internal required IDialogs Dialogs { get; init; }
    internal required IToolPicker Picker { get; init; }
    internal required INotices Notices { get; init; }
    internal required IActivity Activity { get; init; }
    internal required ThemeBrushes Brushes { get; init; }
    internal required IActivePane Active { get; init; }
    internal required INavigator Navigator { get; init; }
    internal required IWindowLife Life { get; init; }

    /// <summary>The connection of the window to the session host, which shows no terminal itself.</summary>
    internal required SessionController Host { get; init; }

    internal required AppServices Services { get; init; }
}
