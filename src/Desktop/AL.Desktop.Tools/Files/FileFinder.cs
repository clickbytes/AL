using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>Per-panel search controls. Name filters are live, expensive queries require submission.</summary>
internal sealed class FileFinder : StackPanel
{
    private readonly TextBox text, exclusions, minimum, maximum, days, nameMask;
    private readonly CheckBox subfolders, contents, matchCase, pattern, ignoreBuild;
    private readonly Button submit, reveal;
    private readonly StackPanel options;
    private readonly TextBlock message;
    private readonly FileQueryBook book = new();
    private readonly ComboBox history;
    private readonly Button pin;
    private bool updating;
    internal event Action<FileQuery>? Recalled;
    internal event Action? Edited, Submitted, Closed, Reveal;
    internal bool Typing => IsKeyboardFocusWithin;
    internal bool HasScope => subfolders.IsChecked == true;
    internal bool NeedsScan => HasScope || contents.IsChecked == true || pattern.IsChecked == true;

    internal FileFinder(string prefix, FilesPalette palette)
    {
        IsVisible = false;
        Spacing = 2;
        text = Field("Filter", "Filter by name · * and ?", 128);
        exclusions = Field("Exclude", "Exclude names · bin;obj;*.log", 180);
        minimum = Field("MinSize", "Min KiB", 9);
        maximum = Field("MaxSize", "Max KiB", 9);
        days = Field("Days", "Last days", 5);
        subfolders = Check("Subfolders", "Include subfolders");
        contents = Check("Contents", "Contents");
        nameMask = Field("NameMask", "File name mask · e.g. *.cs", 128);
        nameMask.IsVisible = false;
        ignoreBuild = Check("IgnoreBuild", "Skip build folders");
        ToolTip.SetTip(ignoreBuild, "Skip bin, obj, node_modules, .git, .vs, target and dist");
        matchCase = Check("Case", "Match case");
        pattern = Check("Regex", "Regex");
        submit = ButtonFor("Search", "SearchGo", () => Submitted?.Invoke());
        var close = ButtonFor("×", "CloseFilter", () => Closed?.Invoke());
        AutomationProperties.SetName(close, "Close search");
        reveal = ButtonFor("Show in folder", "Reveal", () => Reveal?.Invoke());
        var sizes = new Grid { ColumnDefinitions = new("*,*,*"), ColumnSpacing = 3, Children = { minimum, maximum, days } };
        Grid.SetColumn(maximum, 1);
        Grid.SetColumn(days, 2);
        history = new ComboBox
        {
            Name = prefix + "History", PlaceholderText = "Recent and pinned searches",
            HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 0
        };
        AutomationProperties.SetName(history, "Recent and pinned searches in this panel");
        history.SelectionChanged += (_, _) =>
        {
            if (history.SelectedItem is not ComboBoxItem { Tag: FileQuery query }) return;
            history.SelectedIndex = -1;
            Recalled?.Invoke(query);
        };
        pin = ButtonFor("Pin", "PinSearch", () =>
        {
            book.Toggle(Read(showHidden));
            UpdateHistory();
            UpdatePin();
        });
        ToolTip.SetTip(pin, "Pin this query for this panel until the window closes");
        DockPanel.SetDock(pin, Dock.Right);
        options = new StackPanel
        {
            IsVisible = false, Spacing = 2,
            Children = { new DockPanel { Children = { pin, history } },
                new WrapPanel { Children = { matchCase, pattern, ignoreBuild } }, exclusions, sizes }
        };
        var more = ButtonFor("Options", "Options", () =>
        {
            options.IsVisible = !options.IsVisible;
            UpdatePin();
        });
        DockPanel.SetDock(submit, Dock.Right);
        DockPanel.SetDock(close, Dock.Right);
        Children.Add(new DockPanel { Children = { close, submit, text } });
        Children.Add(new WrapPanel { Children = { subfolders, contents, more } });
        Children.Add(nameMask);
        var advanced = new ScrollViewer
        {
            Content = options, MaxHeight = 130, IsVisible = options.IsVisible,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };
        options.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) advanced.IsVisible = options.IsVisible;
        };
        Children.Add(advanced);
        message = WorkspaceStyle.Label("", palette.Muted);
        message.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        DockPanel.SetDock(reveal, Dock.Right);
        Children.Add(new DockPanel { Children = { reveal, message } });

        TextBox Field(string id, string label, int limit)
        {
            var field = new TextBox { Name = prefix + id, Watermark = label, MaxLength = limit, MinWidth = 0 };
            AutomationProperties.SetName(field, label);
            field.PropertyChanged += (_, e) =>
            {
                if (!updating && e.Property == TextBox.TextProperty) Edited?.Invoke();
            };
            return field;
        }
        CheckBox Check(string id, string label)
        {
            var box = new CheckBox { Content = label, Name = prefix + id, MinHeight = 24, Margin = new Thickness(0, 0, 6, 0) };
            box.IsCheckedChanged += (_, _) => { if (!updating) Edited?.Invoke(); };
            return box;
        }
        Button ButtonFor(string label, string id, Action action)
        {
            var button = WorkspaceButtonStyle.CreateOutline(label, palette.Text, palette.Border, prefix + id);
            button.Click += (_, _) => action();
            return button;
        }
    }

    internal FileQuery Read(bool hidden) => new(text.Text ?? "", HasScope, contents.IsChecked == true,
        matchCase.IsChecked == true, pattern.IsChecked == true, hidden, exclusions.Text ?? "",
        minimum.Text ?? "", maximum.Text ?? "", days.Text ?? "",
        nameMask.Text?.Trim() ?? "", ignoreBuild.IsChecked == true);

    internal void Set(FileQuery? query)
    {
        IsVisible = query is not null;
        if (query is null) return;
        updating = true;
        try
        {
            text.Text = query.Text;
            subfolders.IsChecked = query.Subfolders;
            contents.IsChecked = query.Contents;
            matchCase.IsChecked = query.MatchCase;
            pattern.IsChecked = query.Pattern;
            exclusions.Text = query.Exclude;
            minimum.Text = query.Minimum;
            maximum.Text = query.Maximum;
            days.Text = query.Days;
            nameMask.Text = query.NameMask;
            nameMask.IsVisible = query.Contents;
            ignoreBuild.IsChecked = query.IgnoreBuild;
            options.IsVisible = query.IgnoreBuild || query.MatchCase || query.Pattern || query.Exclude.Length + query.Minimum.Length +
                query.Maximum.Length + query.Days.Length > 0;
        }
        finally { updating = false; }
    }

    private bool showHidden;

    internal void Remember(bool hidden)
    {
        book.Remember(Read(hidden));
        UpdateHistory();
    }

    private void UpdateHistory() => history.ItemsSource = book.Queries.Select(q => new ComboBoxItem
    {
        Content = (book.Pinned(q) ? "★ " : "") + (q.Contents ? "Contents · " : "") + q.Text, Tag = q
    }).ToArray();

    private void UpdatePin()
    {
        pin.IsEnabled = !string.IsNullOrWhiteSpace(text.Text);
        pin.Content = book.Pinned(Read(showHidden)) ? "Unpin" : "Pin";
    }

    internal void ShowState(string status, bool running, bool canReveal, bool hidden)
    {
        showHidden = hidden;
        if (options.IsVisible) UpdatePin();
        nameMask.IsVisible = contents.IsChecked == true;
        submit.Content = running ? "Stop" : NeedsScan ? "Search" : "List";
        text.Watermark = contents.IsChecked == true ? "Search UTF-8 files up to 1 MiB" : "Filter by name · * and ?";
        reveal.IsVisible = HasScope && canReveal;
        message.Text = status;
        ToolTip.SetTip(message, status);
    }

    internal bool DismissHistory()
    {
        if (!history.IsDropDownOpen) return false;
        history.IsDropDownOpen = false;
        return true;
    }

    internal bool HandleKey(KeyEventArgs key)
    {
        if (key.KeyModifiers != KeyModifiers.None || key.Source is not TextBox) return false;
        if (key.Key == Key.Enter) Submitted?.Invoke();
        else if (key.Key != Key.Down) return false;
        return true;
    }

    internal void FocusText()
    {
        text.Focus();
        text.SelectAll();
    }
}
