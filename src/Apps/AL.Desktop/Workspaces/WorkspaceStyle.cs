using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum WorkspaceIcon
{
    Close, Search, Sidebar, Details, Plus, ChevronUp, ChevronDown, ChevronRight, SplitRight, SplitDown,
    Move, Minimize, Maximize, Restore, FullScreen, Theme, Terminal, Eye, Trash, Rename
}

internal static class WorkspaceStyle
{
    internal const string RestoreOwnerChangedLabel = "Host changed";
    internal const string RestoreOwnerChangedDetail =
        "The saved terminal belongs to a different host. That host may still be running. If you switched builds, open the earlier build to check.";

    internal static string ProfileLabel(string profile) => profile switch
    {
        "pwsh" => "PowerShell 7", "powershell" => "PowerShell", "cmd" => "Command Prompt",
        "generic" => "Terminal", _ => profile
    };

    public const int TitleHeight = 28;
    public const int BarHeight = 24;
    public const int RowHeight = 22;
    public const int FontSize = 12;
    public const int IconSize = 14;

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
                WorkspaceIcon.Eye => "M1 7Q7 -1 13 7Q7 15 1 7ZM9 7A2 2 0 1 1 5 7A2 2 0 1 1 9 7Z",
                WorkspaceIcon.Trash => "M2 3.5H12M5 3V1.5H9V3M3.5 4L4 12.5H10L10.5 4M6 6V10M8 6V10",
                WorkspaceIcon.Rename => "M2 12L3 8.5L9.5 2L12 4.5L5.5 11ZM8 3.5L10.5 6",
                WorkspaceIcon.Terminal => "M2 3L6 7L2 11M7 11H12",
                WorkspaceIcon.Close => "M3.5 3.5L10.5 10.5M10.5 3.5L3.5 10.5",
                WorkspaceIcon.Search => "M10 6.25A3.75 3.75 0 1 1 2.5 6.25A3.75 3.75 0 1 1 10 6.25M9 9L12 12",
                WorkspaceIcon.Sidebar => "M2.5 2.5H11.5V11.5H2.5ZM5.5 2.5V11.5",
                WorkspaceIcon.Details => "M2.5 2.5H11.5V11.5H2.5ZM8.5 2.5V11.5",
                WorkspaceIcon.Plus => "M2 7.5H13M7.5 2V13",
                WorkspaceIcon.ChevronRight => "M5.5 3.5L9 7L5.5 10.5",
                WorkspaceIcon.ChevronUp => "M3.5 8.5L7 5L10.5 8.5",
                WorkspaceIcon.ChevronDown => "M3.5 5.5L7 9L10.5 5.5",
                WorkspaceIcon.SplitRight => "M1.5 2.5H12.5V11.5H1.5ZM7.5 2.5V11.5",
                WorkspaceIcon.SplitDown => "M1.5 2.5H12.5V11.5H1.5ZM1.5 7.5H12.5",
                WorkspaceIcon.Move => "M6 3.5H2.5V11.5H10.5V8M8 2.5H11.5V6M11.5 2.5L6 8",
                WorkspaceIcon.Minimize => "M3 7.5H11",
                WorkspaceIcon.Maximize => "M3.5 3.5H10.5V10.5H3.5Z",
                WorkspaceIcon.Restore => "M2.5 5.5H8.5V11.5H2.5ZM5.5 5.5V2.5H11.5V8.5H8.5",
                WorkspaceIcon.FullScreen => "M5 2.5H2.5V5M9 2.5H11.5V5M2.5 9V11.5H5M11.5 9V11.5H9",
                WorkspaceIcon.Theme => "M11.5 7A4.5 4.5 0 1 1 2.5 7A4.5 4.5 0 1 1 11.5 7M7 2.5V11.5",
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
