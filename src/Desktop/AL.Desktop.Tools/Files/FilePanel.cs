using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>A folder and its visible rows. Filtering never removes marks from the underlying folder.</summary>
internal sealed class FilePanel : Border
{
    private readonly ListBox list = new() { Background = Brushes.Transparent, BorderThickness = default, Focusable = true };
    private readonly TextBlock count;
    private readonly Button clear;
    private readonly FilePanelBar bar;
    private readonly FilesPalette colors;
    private readonly FileMarks marks = new();
    private FileTabs tabs = new();
    private FileHistory history => tabs.History;
    private FileEntry[] entries = [];
    private readonly ObservableCollection<FileEntry> matches = [];
    private IReadOnlyList<FileEntry> shown = [];
    private string? before;
    private string status = "";
    private bool details, descending, hidden;
    private FileOrder order;
    private int hiddenMarks;
    private CancellationTokenSource? job;

    internal string? Folder { get; private set; }
    internal FileEntry? Current => list.SelectedItem as FileEntry;
    internal bool Editing => bar.Address.IsKeyboardFocusWithin;
    internal bool InList => list.IsKeyboardFocusWithin;
    internal string? Address => bar.Address.Text;
    internal FileFinder Finder { get; }
    internal bool Searching => Finder.IsVisible;
    internal bool Recursive => Searching && Finder.HasScope;
    internal bool Scanning => job is not null;
    internal bool HiddenMarks => hiddenMarks > 0;
    internal bool HasMarks => marks.Count > 0;
    internal bool HasFolderMarks => marks.HasFolders;
    internal IReadOnlySet<string> MarkedFolders() => HasMarks ? marks.Folders() :
        new HashSet<string>(Current is { IsFolder: true, IsParent: false } row ? [row.Path] : [], StringComparer.OrdinalIgnoreCase);
    internal int MarkCount => marks.Count;
    internal bool ShowHidden
    {
        get => hidden;
        set
        {
            if (value == hidden) return;
            hidden = value;
            Filter();
        }
    }

    internal event Action? Changed;
    internal event Action<FilePanel, string>? NavigateRequested;
    internal event Action<FilePanel>? Activated;
    internal event Action<FilePanel>? OpenRequested;
    internal event Action<FilePanel>? BrowseRequested;
    internal event Action<Control, bool>? MenuRequested;

    internal FilePanel(string side, FilesPalette colors)
    {
        this.colors = colors;
        BorderThickness = new Thickness(1);
        BorderBrush = colors.Border;
        Background = colors.Background;
        Padding = new Thickness(4);
        var prefix = "Files" + side;
        Finder = new(prefix, colors);
        bar = new(this, side, colors, () => BrowseRequested?.Invoke(this));
        Finder.Recalled += query =>
        {
            hidden = query.Hidden;
            Finder.Set(query);
            Filter();
            Finder.FocusText();
        };
        Finder.Edited += Filter;
        Finder.Closed += CloseSearch;
        Finder.Reveal += RevealCurrent;
        Finder.Submitted += Submit;
        list.Name = prefix + "List";
        AutomationProperties.SetName(list, side + " files");
        list.Foreground = colors.Text;
        list.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.MinHeightProperty, 25d),
                new Setter(ListBoxItem.PaddingProperty, new Thickness(0, 0, FileColumns.Inset, 0)),
                new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        });
        Styles.Add(new Style(s => s.OfType<ListBox>().Class("active-files").Descendant()
            .OfType<ListBoxItem>().Class(":selected").Descendant().OfType<Border>().Class("file-cursor"))
        {
            Setters = { new Setter(Border.BackgroundProperty, colors.Accent) }
        });
        Styles.Add(new Style(s => s.OfType<ListBox>().Class("inactive-files").Descendant().OfType<ListBoxItem>().Class(":selected"))
        {
            Setters = { new Setter(OpacityProperty, 0.62d) }
        });
        // Preserve the click target and row alignment while hiding empty marks at rest.
        list.Styles.Add(new Style(s => s.OfType<CheckBox>())
            { Setters = { new Setter(OpacityProperty, 0d) } });
        foreach (var state in new[] { ":selected", ":pointerover" })
            list.Styles.Add(new Style(s => s.OfType<ListBoxItem>().Class(state).Descendant().OfType<CheckBox>())
                { Setters = { new Setter(OpacityProperty, 1d) } });
        list.Styles.Add(new Style(s => s.OfType<CheckBox>().Class(":checked"))
            { Setters = { new Setter(OpacityProperty, 1d) } });
        list.ItemTemplate = new FuncDataTemplate<FileEntry>((entry, _) => entry is null ? new TextBlock() : Row(entry));
        list.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            var pointer = e.TryGetPosition(list, out var point);
            if (pointer)
            {
                var row = (list.InputHitTest(point) as Visual)?.FindAncestorOfType<ListBoxItem>(true);
                list.SelectedItem = row?.DataContext as FileEntry;
            }
            FocusList();
            RequestMenu(pointer);
        };
        list.DoubleTapped += (_, e) =>
        {
            if (e.Source is not Visual source || source.FindAncestorOfType<ListBoxItem>(true) is null ||
                source.FindAncestorOfType<CheckBox>(true) is not null) return;
            e.Handled = true;
            OpenRequested?.Invoke(this);
        };
        count = WorkspaceStyle.Label("", colors.Muted);
        count.Name = prefix + "Count";
        count.Margin = new Thickness(6, 4, 0, 0);
        count.TextTrimming = TextTrimming.CharacterEllipsis;
        clear = WorkspaceButtonStyle.CreateOutline("Clear", colors.Text, colors.Border, prefix + "ClearMarks");
        clear.IsVisible = false;
        clear.Click += (_, _) => { marks.Restore([], entries); Display(Current?.Path); FocusList(); };
        DockPanel.SetDock(clear, Dock.Right);
        var footer = new DockPanel { Children = { clear, count } };
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        Child = new DockPanel { Children = { bar, footer, list } };
        list.SelectionChanged += (_, _) => UpdateCount();
        GotFocus += (_, _) => Activated?.Invoke(this);
        PointerPressed += (_, _) => Activated?.Invoke(this);
        DetachedFromVisualTree += (_, _) => StopSearch();
    }

    // An obsolete read can return without Show or a filesystem exception. Do not retain its navigation request.
    internal IDisposable Reading(string folder) => new FolderRead(tabs, bar.Reading.Begin($"Reading {folder}…", animate: false));

    private sealed class FolderRead(FileTabs owner, IDisposable indicator) : IDisposable
    {
        public void Dispose()
        {
            owner.Cancel();
            indicator.Dispose();
        }
    }

    internal void Highlight(bool active)
    {
        list.Classes.Set("active-files", active);
        list.Classes.Set("inactive-files", !active);
        BorderBrush = active ? colors.Accent : colors.Border;
        bar.Address.Background = active ? colors.Selected : colors.Surface;
        bar.Address.Foreground = active ? colors.Text : colors.Muted;
        count.Foreground = active ? colors.Accent : colors.Muted;
    }

    internal void EditPath() => bar.Edit();

    internal void RequestMenu(bool pointer = false)
    {
        Activated?.Invoke(this);
        var anchor = list.SelectedIndex >= 0 ? list.ContainerFromIndex(list.SelectedIndex) : null;
        MenuRequested?.Invoke(anchor ?? list, pointer);
    }

    internal void FocusList()
    {
        if (list.SelectedIndex >= 0)
        {
            list.ScrollIntoView(list.SelectedIndex);
            if (list.ContainerFromIndex(list.SelectedIndex)?.Focus() == true) return;
        }
        list.Focus();
    }

    internal bool HandleKey(KeyEventArgs key)
    {
        switch (key.Key, key.KeyModifiers)
        {
            case (Key.F, KeyModifiers.Control): Find(); break;
            case (Key.F7, KeyModifiers.Alt): Find(true); break;
            case (Key.F7, KeyModifiers.Alt | KeyModifiers.Shift): Find(true, true); break;
            case (Key.Left, KeyModifiers.Alt): Travel(-1); break;
            case (Key.Right, KeyModifiers.Alt): Travel(1); break;
            case (Key.L, KeyModifiers.Control): EditPath(); break;
            case (Key.Enter, KeyModifiers.None) when Editing: Navigate(Address?.Trim() ?? ""); break;
            case (Key.Back, KeyModifiers.None) when InList: Up(); break;
            default:
                if (!Searching || !Finder.Typing || !Finder.HandleKey(key)) return false;
                if (key.Key == Key.Down) FocusList();
                break;
        }
        return true;
    }

    internal bool TryDismiss()
    {
        if (bar.DismissTabs() || Searching && Finder.DismissHistory()) return true;
        if (Editing) { bar.EndEdit(); FocusList(); }
        else if (Scanning) { StopSearch(); Finder.FocusText(); }
        else if (Searching) CloseSearch();
        else return false;
        return true;
    }

    internal void Up()
    {
        if (Folder is not null && Path.GetDirectoryName(Folder) is { } parent) Navigate(parent);
    }

    internal void Travel(int direction)
    {
        var target = direction < 0 ? history.Previous : history.Next;
        if (target is not null) Navigate(target.Folder, direction);
    }

    internal void RevealCurrent()
    {
        if (Current is { IsParent: false } item && Path.GetDirectoryName(item.Path) is { } folder)
            Navigate(folder, select: item.Path);
    }

    internal void Navigate(string folder, int step = 0, string? select = null)
    {
        Activated?.Invoke(this);
        StopSearch();
        history.Request(folder, step, select);
        NavigateRequested?.Invoke(this, folder);
    }

    internal void ChangeTab(int? index = null, bool close = false)
    {
        if (Folder is null || NavigateRequested is null || tabs.Request(Folder, index, close) is not { } target) return;
        Activated?.Invoke(this);
        StopSearch();
        NavigateRequested(this, target);
    }

    internal void NavigationFailed() => tabs.Cancel();

    private FileVisit? Capture() => Folder is null ? null : new(Folder, Current?.Path, before, marks.All(),
        Searching ? Finder.Read(hidden) : null, [.. matches], Scanning ? "Stopped · partial results" : status,
        order, descending, hidden, details);

    internal void CopyFrom(FilePanel source)
    {
        if (source == this || source.Capture() is not { } state) return;
        tabs.Adopt(state.Folder, Capture());
        Restore(state, source.entries);
    }

    internal void SwapWith(FilePanel other)
    {
        if (other == this || Capture() is not { } left || other.Capture() is not { } right) return;
        var mine = entries;
        tabs.Cancel();
        other.tabs.Cancel();
        (tabs, other.tabs) = (other.tabs, tabs);
        Restore(right, other.entries);
        other.Restore(left, mine);
    }

    private IReadOnlyDictionary<string, string>? badges;
    internal void ShowGit(IReadOnlyDictionary<string, string> changes)
    {
        badges = changes;
        Display(Current?.Path);
    }

    private void Restore(FileVisit state, FileEntry[] listing)
    {
        badges = null;
        StopSearch();
        Folder = state.Folder;
        entries = listing;
        hidden = state.Hidden;
        details = state.Details;
        order = state.Order;
        descending = state.Descending;
        before = state.Before;
        status = state.Status;
        marks.Restore(state.Marks, entries);
        Finder.Set(state.Query);
        matches.Clear();
        foreach (var item in state.Matches) matches.Add(item);
        ValidateMatches();
        bar.UpdatePath(Folder, tabs);
        Display(state.Cursor);
    }

    internal void Show(FolderListing listing, string? select = null)
    {
        badges = null;
        StopSearch();
        var previous = Capture();
        if ((tabs.Arrive(listing.Folder, previous) ?? history.Arrive(listing.Folder, previous, ref select)) is { } state)
        {
            Restore(state, listing.Entries);
            return;
        }
        var same = FileHistory.Same(Folder, listing.Folder);
        if (!same || select is not null)
        {
            Finder.Set(null);
            matches.Clear();
            before = null;
        }
        select ??= same ? previous?.Cursor : Folder;
        entries = listing.Entries;
        marks.Restore(same ? previous?.Marks ?? [] : [], entries);
        Folder = listing.Folder;
        ValidateMatches();
        if (entries.Any(item => item.Path == select && item.Hidden)) hidden = true;
        bar.UpdatePath(Folder, tabs);
        Display(select);
    }

    // A folder refresh can follow a move, delete or rewrite. Results from other folders are read-only.
    private void ValidateMatches()
    {
        if (matches.Count == 0) return;
        var local = entries.ToHashSet();
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            var match = matches[i];
            if (FileHistory.Same(Path.GetDirectoryName(match.Path), Folder) && !local.Contains(match.MatchLine > 0 ? match with { MatchLine = 0 } : match))
            {
                matches.RemoveAt(i);
                status = "Folder changed · Search again to update";
            }
        }
    }

    internal string[] Selection(bool filesOnly = false) => marks.Selection(entries, Current, filesOnly);

    internal void ToggleMark()
    {
        if (Recursive || Current is not { IsParent: false } item) return;
        var marked = !marks.Contains(item);
        SetMark(item, marked);
        var box = list.ContainerFromIndex(list.SelectedIndex)?.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault();
        if (box is not null) box.IsChecked = marked;
        if (list.SelectedIndex + 1 < shown.Count) list.SelectedIndex++;
        FocusList();
    }

    private void SetMark(FileEntry item, bool marked)
    {
        marks.Set(item, marked);
        UpdateCount();
    }

    private void UpdateCount()
    {
        var total = shown.Count - (shown.Count > 0 && shown[0].IsParent ? 1 : 0);
        var outside = hiddenMarks;
        clear.IsVisible = HasMarks;
        count.Text = $"{total:N0} {(Searching ? "found" : total == 1 ? "item" : "items")}" +
            (HasMarks ? $"  ·  {MarkCount:N0} marked" : "") +
            (outside == 0 ? "" : $" · {outside} hidden");
        if (marks.Bytes > 0) count.Text += $" · {FileColumns.Size(marks.Bytes)}" + (HasFolderMarks ? " in files" : "");
        if (badges is not null) count.Text += " · Git status at last check";
        ToolTip.SetTip(count, count.Text);
        if (Searching) Finder.ShowState(status, Scanning, Current is { IsParent: false }, hidden);
        Changed?.Invoke();
    }

    internal void Sort(FileOrder value)
    {
        descending = value == order && !descending;
        order = value;
        Display(Current?.Path);
        FocusList();
    }

    internal void SetDetails(bool show)
    {
        if (details == show) return;
        details = show;
        Display(Current?.Path);
    }

    internal void Find(bool recursive = false, bool contents = false)
    {
        Activated?.Invoke(this);
        if (!Searching || recursive || contents)
        {
            if (!Searching) before = Current?.Path;
            var query = Searching ? Finder.Read(hidden) : new FileQuery("", Hidden: hidden);
            Finder.Set(query with { Subfolders = recursive, Contents = contents });
            Filter();
        }
        Finder.FocusText();
    }

    private void CloseSearch()
    {
        StopSearch();
        Finder.Remember(hidden);
        Finder.Set(null);
        matches.Clear();
        Display(before);
        before = null;
        FocusList();
    }

    private void Filter()
    {
        StopSearch();
        matches.Clear();
        status = Finder.NeedsScan ? "Press Enter to search" : "Filter · ↓ to list";
        Display(Current?.Path);
    }

    private IEnumerable<FileEntry> Filtered()
    {
        if (!Searching) return entries.Where(e => hidden || !e.Hidden);
        if (Finder.NeedsScan) return matches;
        try
        {
            var query = Finder.Read(hidden);
            var matcher = new FileMatcher(query);
            return entries.Where(e => !matcher.Excluded(e) && matcher.Candidate(e));
        }
        catch (ArgumentException failure) { status = failure.Message; return []; }
    }

    private void Display(string? select)
    {
        bar.UpdateSort(order, descending, details);
        var filtered = Filtered();
        var comparer = new FileRowOrder(order, descending);
        list.ItemsSource = null;
        if (Scanning)
        {
            var rows = matches.Order(comparer).ToArray();
            matches.Clear();
            foreach (var item in rows) matches.Add(item);
            shown = matches;
        }
        else
            shown = order == FileOrder.Name && !descending && !(Searching && Finder.NeedsScan)
                ? filtered.ToArray() : filtered.Order(comparer).ToArray();
        hiddenMarks = marks.Hidden(shown);
        list.ItemsSource = shown;
        list.SelectedItem = shown.FirstOrDefault(e => e.Path == select)
            ?? shown.FirstOrDefault(e => FileHistory.Same(e.Path, select))
            ?? shown.FirstOrDefault(e => !e.IsParent) ?? shown.FirstOrDefault();
        if (list.SelectedItem is not null) list.ScrollIntoView(list.SelectedIndex);
        UpdateCount();
    }

    internal void StopSearch()
    {
        if (job is not { } running) return;
        job = null;
        running.Cancel();
        status = "Stopped · partial results";
        UpdateCount();
    }

    private void Submit()
    {
        if (Scanning) { StopSearch(); return; }
        Finder.Remember(hidden);
        if (!Finder.NeedsScan) { FocusList(); return; }
        if (Folder is not { } root) return;
        var query = Finder.Read(hidden);
        var running = job = new CancellationTokenSource();
        status = "Searching…";
        matches.Clear();
        shown = matches;
        hiddenMarks = marks.Count;
        list.ItemsSource = matches;
        UpdateCount();
        _ = Task.Run(() =>
        {
            try
            {
                new FileSearch().Run(root, query, batch =>
                    Dispatcher.UIThread.Post(() => Receive(running, batch)), running.Token);
            }
            catch (OperationCanceledException) when (running.IsCancellationRequested) { }
            finally
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (job == running) { job = null; status = "Search interrupted"; UpdateCount(); }
                    running.Dispose();
                });
            }
        });
    }

    private void Receive(CancellationTokenSource source, FileSearchBatch batch)
    {
        if (job != source) return;
        if (batch.End is not null) job = null;
        var comparer = new FileRowOrder(order, descending);
        foreach (var item in batch.Matches)
        {
            if (marks.Contains(item)) hiddenMarks--;
            matches.Insert(comparer.Index(matches, item), item);
        }
        // Keep the focused row, menu and search field mounted as later results arrive.
        if (list.SelectedIndex < 0 && matches.Count > 0) list.SelectedIndex = 0;
        status = $"{batch.End ?? "Searching…"} · {batch.Visited:N0} checked · {batch.Skipped:N0} skipped";
        UpdateCount();
    }

    private static readonly Geometry Document = StreamGeometry.Parse("M3 1.5H8L11 4.5V12.5H3ZM8 1.5V4.5H11M5 7H9M5 9.5H8");

    private Grid Row(FileEntry entry)
    {
        var stripe = new Border { Margin = new Thickness(0, 1) };
        stripe.Classes.Add("file-cursor");
        var symbols = new Grid { ColumnDefinitions = new("*,14"), VerticalAlignment = VerticalAlignment.Center };
        if (!entry.IsParent && !Recursive)
        {
            var box = new CheckBox { IsChecked = marks.Contains(entry), Focusable = false, MinWidth = 0, MinHeight = 0 };
            AutomationProperties.SetName(box, "Mark " + entry.Name);
            box.Click += (_, _) => { SetMark(entry, box.IsChecked == true); FocusList(); };
            symbols.Children.Add(box);
        }
        Control icon = entry.IsFolder
            ? WorkspaceStyle.Icon(entry.IsParent ? WorkspaceIcon.ChevronUp : WorkspaceIcon.FolderOpen)
            : new Avalonia.Controls.Shapes.Path
            {
                Data = Document, Width = 14, Height = 14, Stroke = colors.Muted, StrokeThickness = 1,
                VerticalAlignment = VerticalAlignment.Center
            };
        Grid.SetColumn(icon, 1);
        symbols.Children.Add(icon);
        var name = FileNameLabel.Create(entry, colors, Searching ? Finder.Read(hidden) : null, badges?.GetValueOrDefault(entry.Path));
        var label = new StackPanel
        {
            Children = { name }, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, Recursive ? 3 : 1)
        };
        if (Recursive && Folder is { } root)
            label.Children.Add(new TextBlock
            {
                Text = Path.GetRelativePath(root, Path.GetDirectoryName(entry.Path) ?? root), Foreground = colors.Muted,
                FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis
            });
        ToolTip.SetTip(label, entry.Path);
        var size = new TextBlock
        {
            Text = entry.IsFolder ? "" : FileColumns.Size(entry.Size),
            Foreground = colors.Muted, VerticalAlignment = VerticalAlignment.Center
        };
        size.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(symbols, 1);
        Grid.SetColumn(label, 2);
        Grid.SetColumn(size, 3);
        var row = new Grid
        {
            ColumnDefinitions = FileColumns.Create(details, Recursive), ColumnSpacing = FileColumns.Spacing,
            Children = { stripe, symbols, label, size }
        };
        if (details)
        {
            var time = WorkspaceStyle.Label(entry.IsParent ? "" : entry.ModifiedUtc.ToLocalTime().ToString("yy-MM-dd HH:mm"), colors.Muted);
            time.FontSize = 11;
            time.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(time, 4);
            row.Children.Add(time);
        }
        return row;
    }
}
