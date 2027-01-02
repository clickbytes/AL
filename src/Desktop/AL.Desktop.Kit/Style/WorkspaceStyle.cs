using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum WorkspaceIcon
{
    Close, Search, Sidebar, Details, Plus, ChevronUp, ChevronDown, ChevronRight, SplitRight, SplitDown,
    Move, Minimize, Maximize, Restore, FullScreen, Theme, Terminal, Eye, Trash, Rename,
    ArrowLeft, Sessions, Layout, LayoutRestore, Resume, Extensions, Refresh, Save, Stop, Background,
    Plug, Control, Resources, Settings, Snapshot, Keyboard, Reset, History, Recovery, Archive,
    FolderOpen, Play, Copy, Clipboard, AgentWorking, AgentWaiting, AgentDone, AgentFailed, Information, Failure,
    Explorer, More, Home, Microphone, Bookmark, Swap, Basket, ArrowRight, EyeOff
}

internal static class WorkspaceStyle
{
    internal const string RestoreOwnerChangedLabel = "Not running here";
    internal const string RestoreOwnerChangedDetail =
        "The terminal does not run in this host. It has ended, unless another copy of AL still runs it.";

    internal static string ProfileLabel(string profile) => profile switch
    {
        "generic" => "Terminal", AL.Session.Contracts.KnownShells.Custom => "Custom shell",
        _ => AL.Session.Contracts.KnownShells.Find(profile)?.DisplayName ?? profile
    };

    public const int TitleHeight = 28;
    public const int BarHeight = 24;
    public const int RowHeight = 22;
    public const int FontSize = 12;
    public const int IconSize = 14;
    public const int FieldHeight = TitleHeight;
    public const int PageHeadingSize = 20;
    public const int PagePadding = 24;
    public const int PageWidth = 960;
    public const int PageListWidth = 260;
    public const int ScrollBarRoom = 12;

    internal static TextBlock Label(string text, IBrush color) => new()
    {
        Text = text,
        Foreground = color,
        TextWrapping = TextWrapping.Wrap,
        FontSize = FontSize,
        VerticalAlignment = VerticalAlignment.Center
    };

    internal static Border Inset(Control control) => new() { Padding = new Thickness(8, 3), Child = control };

    internal static Control Strip(TextBlock title, IBrush border, Button? action = null)
    {
        title.FontWeight = FontWeight.SemiBold;
        title.Margin = new Thickness(0);
        var row = new DockPanel { MinHeight = RowHeight };
        if (action is not null)
        {
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }
        row.Children.Add(title);
        return new Border
        {
            Child = row, BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(8, 8, 8, 2), Padding = new Thickness(0, 0, 0, 4)
        };
    }

    public static void Compact(Button button, WorkspaceButtonVariant variant = WorkspaceButtonVariant.Ghost)
    {
        WorkspaceButtonStyle.Mark(button, variant);
        button.MinHeight = button.MinWidth = 0;
        button.Height = RowHeight;
        button.FontSize = FontSize;
        button.Padding = new Thickness(8, 0);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
    }

    public static void OutlineAction(Button button, IBrush foreground, IBrush border,
        WorkspaceButtonVariant variant = WorkspaceButtonVariant.Secondary)
    {
        Compact(button, variant);
        button.Foreground = foreground;
        button.BorderBrush = border;
        button.BorderThickness = new Thickness(1);
        button.Padding = new Thickness(8, 0);
    }

    /// <summary>A part of a page that opens and closes: its header is a line of the page, without a filled bar.</summary>
    internal static Expander Section(string header, Control content, IBrush text, string name)
    {
        var section = new Expander
        {
            Name = name, Header = header, Content = content, Foreground = text, Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        // The stock template reads these for each pointer state of its header.
        foreach (var state in new[] { "", "PointerOver", "Pressed", "Disabled" })
        {
            foreach (var part in new[] { "HeaderForeground", "ChevronForeground" })
                section.Resources[$"Expander{part}{state}"] = text;
            foreach (var part in new[] { "HeaderBackground", "HeaderBorderBrush", "ChevronBackground", "ChevronBorderBrush" })
                section.Resources[$"Expander{part}{state}"] = Brushes.Transparent;
        }
        section.Resources["ExpanderContentBackground"] = section.Resources["ExpanderContentBorderBrush"] = Brushes.Transparent;
        section.Resources["ExpanderHeaderPadding"] = section.Resources["ExpanderContentPadding"] = new Thickness(0, 4);
        section.Resources["ExpanderMinHeight"] = (double)TitleHeight;
        return section;
    }

    public static TextBlock SectionHeading(string title, IBrush accent) => new()
    {
        Text = title, Foreground = accent, FontSize = FontSize, FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(0, 3, 0, 2),
        VerticalAlignment = VerticalAlignment.Center
    };

    public static Control Icon(WorkspaceIcon icon) => new LineIcon(icon);

    // Keep a fixed view box so short strokes (e.g. minimize) retain their proportions.
    private sealed class LineIcon : Control
    {
        private readonly Geometry shape;

        static LineIcon() => AffectsRender<LineIcon>(TextElement.ForegroundProperty);

        public LineIcon(WorkspaceIcon icon)
        {
            Width = Height = IconSize;
            IsHitTestVisible = false;
            VerticalAlignment = VerticalAlignment.Center;
            shape = Geometry.Parse(icon switch
            {
                WorkspaceIcon.Bookmark => "M3 1.5H11V12.5L7 9.5L3 12.5Z",
                WorkspaceIcon.Swap => "M1.5 4.5H12L9 1.5M12.5 9.5H2L5 12.5",
                WorkspaceIcon.Basket => "M1 5.5H13M2 5.5L3.5 12H10.5L12 5.5M4 5L6 1.5M10 5L8 1.5M5.5 7.5V10M8.5 7.5V10",
                WorkspaceIcon.ArrowRight => "M2 7H11.5M7.5 3L11.5 7L7.5 11",
                WorkspaceIcon.EyeOff => "M1.5 1.5L12.5 12.5M3 5Q2 5.5 1 7Q4 11 8 10.5M6 3.2Q10 2.5 13 7L11 9",
                WorkspaceIcon.Home => "M1.5 7L7 2L12.5 7M3 6V12H11V6",
                WorkspaceIcon.Microphone => "M5 3A2 2 0 0 1 9 3V6.5A2 2 0 0 1 5 6.5ZM2.5 6.5A4.5 4.5 0 0 0 11.5 6.5M7 11V13M4.5 13H9.5",
                WorkspaceIcon.Eye => "M1 7Q7 -1 13 7Q7 15 1 7ZM9 7A2 2 0 1 1 5 7A2 2 0 1 1 9 7Z",
                WorkspaceIcon.Trash => "M2 3.5H12M5 3V1.5H9V3M3.5 4L4 12.5H10L10.5 4M6 6V10M8 6V10",
                WorkspaceIcon.Rename => "M2 12L3 8.5L9.5 2L12 4.5L5.5 11ZM8 3.5L10.5 6",
                WorkspaceIcon.Terminal => "M2 3L6 7L2 11M7 11H12",
                WorkspaceIcon.Close => "M3.5 3.5L10.5 10.5M10.5 3.5L3.5 10.5",
                WorkspaceIcon.Search => "M10 6.25A3.75 3.75 0 1 1 2.5 6.25A3.75 3.75 0 1 1 10 6.25M9 9L12 12",
                WorkspaceIcon.Sidebar => "M2.5 2.5H11.5V11.5H2.5ZM5.5 2.5V11.5",
                WorkspaceIcon.Explorer => "M2 3H12M5 7H12M5 11H12",
                WorkspaceIcon.Details => "M2.5 2.5H11.5V11.5H2.5ZM8.5 2.5V11.5",
                WorkspaceIcon.Plus => "M2 7.5H13M7.5 2V13",
                WorkspaceIcon.ChevronRight => "M5.5 3.5L9 7L5.5 10.5",
                WorkspaceIcon.ChevronUp => "M3.5 8.5L7 5L10.5 8.5",
                WorkspaceIcon.ChevronDown => "M3.5 5.5L7 9L10.5 5.5",
                WorkspaceIcon.SplitRight => "M1.5 2.5H12.5V11.5H1.5ZM7 2.5V11.5M9.75 5V9M8 7H11.5",
                WorkspaceIcon.SplitDown => "M1.5 1.5H12.5V12.5H1.5ZM1.5 7H12.5M7 8V11.5M5.25 9.75H8.75",
                WorkspaceIcon.More => "M2.5 7H3.5M6.5 7H7.5M10.5 7H11.5",
                WorkspaceIcon.Move => "M6 3.5H2.5V11.5H10.5V8M8 2.5H11.5V6M11.5 2.5L6 8",
                WorkspaceIcon.Minimize => "M3 7.5H11",
                WorkspaceIcon.Maximize => "M3.5 3.5H10.5V10.5H3.5Z",
                WorkspaceIcon.Restore => "M2.5 5.5H8.5V11.5H2.5ZM5.5 5.5V2.5H11.5V8.5H8.5",
                WorkspaceIcon.FullScreen => "M5 2.5H2.5V5M9 2.5H11.5V5M2.5 9V11.5H5M11.5 9V11.5H9",
                WorkspaceIcon.Theme => "M11.5 7A4.5 4.5 0 1 1 2.5 7A4.5 4.5 0 1 1 11.5 7M7 2.5V11.5",
                WorkspaceIcon.ArrowLeft => "M12 7H2.5M6.5 3L2.5 7L6.5 11",
                WorkspaceIcon.Sessions => "M2 2.5H10V9.5H2ZM4 11.5H12V4.5",
                WorkspaceIcon.Layout => "M1.5 2H12.5V12H1.5ZM7 2V12M1.5 7H12.5",
                WorkspaceIcon.LayoutRestore => "M1.5 2H12.5V12H1.5ZM7 2V7H12.5",
                WorkspaceIcon.Resume => "M2 2.5H11V9.5H2ZM4 11.5H12M6.5 4.5V7.5L9 6",
                WorkspaceIcon.Extensions => "M4 2H10V5H12V11H9V13H3V10H1V4H4ZM4 4V10H9V5H6V2",
                WorkspaceIcon.Refresh => "M11 5A5 5 0 1 0 11.5 8M9 2.5H11.5V5",
                WorkspaceIcon.Save => "M2 1.5H10L12 3.5V12H2ZM4 1.5V5H9V1.5M4 12V8H10V12",
                WorkspaceIcon.Stop => "M3 3H11V11H3Z",
                WorkspaceIcon.Background => "M2 4H8V11H2ZM7 7L11.5 2.5M8.5 2.5H11.5V5.5",
                WorkspaceIcon.Plug => "M4 2V5M9 2V5M2.5 5H10.5V7A4 4 0 0 1 6.5 11V13M6.5 5V2",
                WorkspaceIcon.Control => "M2 2H12V12H2ZM5 5H9V9H5Z",
                WorkspaceIcon.Resources => "M2 2H12V12H2ZM4 4H6V6H4ZM8 4H10V6H8ZM4 8H6V10H4ZM8 8H10V10H8Z",
                WorkspaceIcon.Settings => "M11.4 5.7L13.2 5.9L13.2 8.1L11.4 8.3L11.1 9.2L12.2 10.6L10.6 12.2L9.2 11.1L8.3 11.4L8.1 13.2L5.9 13.2L5.7 11.4L4.8 11.1L3.4 12.2L1.8 10.6L2.9 9.2L2.6 8.3L0.8 8.1L0.8 5.9L2.6 5.7L2.9 4.8L1.8 3.4L3.4 1.8L4.8 2.9L5.7 2.6L5.9 0.8L8.1 0.8L8.3 2.6L9.2 2.9L10.6 1.8L12.2 3.4L11.1 4.8ZM9 7A2 2 0 1 1 5 7A2 2 0 1 1 9 7Z",
                WorkspaceIcon.Snapshot => "M2 4H4L5 2H9L10 4H12V11H2ZM9 7.5A2 2 0 1 1 5 7.5A2 2 0 1 1 9 7.5",
                WorkspaceIcon.Keyboard => "M1.5 3H12.5V10H1.5ZM3 5H4M6 5H7M9 5H10M3 7H4M6 7H7M9 7H10M4 9H10",
                WorkspaceIcon.Reset => "M2.5 4.5A5 5 0 1 1 2 8M2.5 1.5V4.5H5.5",
                WorkspaceIcon.History => "M2.5 4A5 5 0 1 1 2 8M2.5 1V4H5.5M7 4V7L9 8",
                WorkspaceIcon.Recovery => "M2.5 4A5 5 0 1 1 2 8M2.5 1V4H5.5M7 4V7L9 8M9.5 2.5L12 5",
                WorkspaceIcon.Archive => "M1.5 2H12.5V4H1.5ZM2.5 5V12H11.5V5ZM5 7H9",
                WorkspaceIcon.FolderOpen => "M1.5 3H5L6.5 4.5H12L10.5 11H2Z",
                WorkspaceIcon.Play => "M3 2L11 7L3 12Z",
                WorkspaceIcon.Copy => "M4 4H11V12H4ZM2 9V2H9",
                WorkspaceIcon.Clipboard => "M4 2H10V3.5H11V12H3V3.5H4ZM5 2V1.5H9V2",
                // Each agent state differs in shape, not only in color.
                WorkspaceIcon.AgentWorking => "M7 2A5 5 0 1 1 2 7",
                WorkspaceIcon.AgentWaiting => "M3.5 10V6.5A3.5 3.5 0 0 1 10.5 6.5V10M2 10H12M6 12.5H8",
                WorkspaceIcon.AgentDone => "M2 7.5L5.5 11L12 3.5",
                WorkspaceIcon.AgentFailed => "M7 1.5L13 12H1ZM7 5.5V8.5M7 10V10.5",
                WorkspaceIcon.Information => "M12.5 7A5.5 5.5 0 1 1 1.5 7A5.5 5.5 0 1 1 12.5 7M7 6.5V10M7 4V4.5",
                WorkspaceIcon.Failure => "M12.5 7A5.5 5.5 0 1 1 1.5 7A5.5 5.5 0 1 1 12.5 7M5 5L9 9M9 5L5 9",
                _ => throw new ArgumentOutOfRangeException(nameof(icon))
            });
        }

        public override void Render(DrawingContext context)
        {
            var brush = GetValue(TextElement.ForegroundProperty);
            context.DrawGeometry(null, new Pen(brush, 1, lineCap: PenLineCap.Square), shape);
        }
    }
}
