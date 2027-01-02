using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AL.Desktop;

internal static class QuickLook
{
    internal static Task ShowAsync(IDialogs dialogs, string path, Func<bool>? current = null) =>
        ShowAsync(dialogs, Path.GetFileName(path), path, () => QuickLookReader.Load(path), current);

    internal static Task ShowJsonAsync(IDialogs dialogs, string json, Func<bool>? current = null) =>
        ShowAsync(dialogs, "Selected JSON", null, () => QuickLookReader.Json(json), current);

    internal static bool Expected(Exception exception) => exception is IOException or InvalidDataException
        or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException or XmlException;

    private static async Task ShowAsync(IDialogs dialogs, string title, string? path,
        Func<QuickDocument> load, Func<bool>? current)
    {
        QuickDocument? document;
        try { document = await PreviewRead.RunAsync(dialogs, title, "Reading preview…", Task.Run(load), current); }
        catch (Exception failure) when (Expected(failure)) { document = QuickLookReader.Message(failure.Message); }

        if (document is null) return;
        using var image = document as QuickImage;
        if (!dialogs.CanOpen || current?.Invoke() == false) return;
        var theme = dialogs.Theme;
        var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Primary);
        close.IsCancel = true;
        var status = new TextBlock
        {
            Name = "QuickLookStatus", Text = document.Summary, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse(theme.Muted)
        };
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10,
            Children = { status, close } };
        Grid.SetColumn(close, 1);

        using var log = document is QuickText { Kind: QuickTextKind.Log } live && path is not null
            ? new QuickLog(path, live, theme, status) : null;
        using var bitmap = ImageBitmap(image);
        var preview = new Border
        {
            Name = "QuickLookPreview", Background = Brush.Parse(theme.Background), Padding = new Thickness(12),
            Height = Math.Clamp(dialogs.Area.Height - 175, 140, 540),
            Child = Content(document, theme, bitmap, log)
        };
        var dialog = new Window
        {
            Title = title, Width = 860, SizeToContent = SizeToContent.Height,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { preview, actions } }
        };
        close.Click += (_, _) => dialogs.Close(dialog);
        await dialogs.ShowAsync<bool>(dialog, Opened, KeyDown);

        void Opened()
        {
            if (preview.Child is TreeView tree) tree.Focus();
            else if (preview.Child is ListBox table) table.Focus();
            else close.Focus();
        }

        void KeyDown(KeyEventArgs e)
        {
            log?.OnKey(e);
            if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
            var scroll = log?.Viewer ?? preview.Child as ScrollViewer;
            if (scroll is null) return;
            if (e.Key == Key.PageUp) scroll.PageUp();
            else if (e.Key == Key.PageDown) scroll.PageDown();
            else return;
            e.Handled = true;
        }
    }

    internal static Bitmap? ImageBitmap(QuickImage? image)
    {
        return image is null ? null : new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul,
            image.Bitmap.GetPixels(), new PixelSize(image.Bitmap.Width, image.Bitmap.Height), new Vector(96, 96), image.Bitmap.RowBytes);
    }

    internal static Control Content(QuickDocument document, TerminalTheme theme, Bitmap? bitmap, QuickLog? log = null,
        bool sidePreview = false) =>
        document switch
        {
            QuickImage => new Image { Source = bitmap, Stretch = Stretch.Uniform },
            QuickJson data => new TreeView { Name = "QuickLookJson", Items = { Branch(data.Root, true) } },
            QuickTable data => Table(data, theme),
            QuickText when log is not null => log.Content,
            QuickText data => new ScrollViewer
            {
                HorizontalScrollBarVisibility = data.Kind == QuickTextKind.Code ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
                Content = QuickTextView.Create(data.Kind == QuickTextKind.Log ? data with { Kind = QuickTextKind.Plain } : data, theme, sidePreview)
            },
            _ => throw new InvalidOperationException("Unknown preview format.")
        };

    private static TreeViewItem Branch(QuickJson.Node node, bool expand)
    {
        var item = new TreeViewItem { Header = node.Label, IsExpanded = expand };
        foreach (var child in node.Children) item.Items.Add(Branch(child, false));
        return item;
    }

    private static ListBox Table(QuickTable data, TerminalTheme theme)
    {
        var widths = new int[data.Rows.Max(row => row.Length)];
        foreach (var row in data.Rows)
            for (int i = 0; i < row.Length; i++)
                widths[i] = Math.Max(widths[i], Math.Clamp(24 + row[i].Length * 9, 96, 360));
        var table = new ListBox
        {
            Name = "QuickLookTable", ItemsSource = data.Rows,
            ItemTemplate = new FuncDataTemplate<string[]>((row, _) =>
            {
                var cells = new StackPanel { Orientation = Orientation.Horizontal };
                if (row is null) return cells;
                var first = ReferenceEquals(row, data.Rows[0]);
                for (int i = 0; i < row.Length; i++)
                {
                    var value = new SelectableTextBlock
                    {
                        Text = row[i].ReplaceLineEndings(" ↵ "), Width = widths[i],
                        FontWeight = first ? FontWeight.SemiBold : FontWeight.Normal,
                        Foreground = Brush.Parse(first ? theme.Accent : theme.Text), TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    ToolTip.SetTip(value, row[i]);
                    cells.Children.Add(value);
                }
                return cells;
            })
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(table, ScrollBarVisibility.Auto);
        return table;
    }
}
