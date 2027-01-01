using System.Diagnostics;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

[Flags]
internal enum FooterItems { Folder = 1, Git = 2, Cpu = 4, Memory = 8, All = 15 }

internal sealed class PaneFooter : Border
{
    internal const double BarHeight = 20;
    private readonly TextBlock status = Field("PaneStatus");
    private readonly StackPanel readings = new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    private PaneFeedback? feedback;
    private readonly TextBlock folder = Field("PaneFolder");
    private readonly TextBlock git = Field("PaneGit");
    private readonly TextBlock cpu = Field("PaneCpu");
    private readonly TextBlock memory = Field("PaneMemory");
    private (Guid Owner, Guid Id) identity;
    private readonly FooterSparkline cpuGraph = new(isCpu: true);
    private readonly FooterSparkline memoryGraph = new(isCpu: false);
    private Button cpuButton = null!;
    private Button memoryButton = null!;
    private bool showResourceGraphs;

    internal Action<Control, bool>? OpenMetric { get; set; }
    internal Action<string>? OpenFolder { get; set; }
    internal Action<string>? FolderChanged { get; set; }
    internal string? LastFolder => lastFolder;

    internal bool ShowResourceGraphs
    {
        get => showResourceGraphs;
        set
        {
            if (showResourceGraphs == value) return;
            showResourceGraphs = value;
            RenderFields();
        }
    }
    private string? lastFolder;
    private bool sampling;
    private FooterItems options;
    private string branchLabel = "";
    private string cpuLabel = "CPU —";
    private string peakLabel = "Peak —";
    // True until the folder of this terminal was read once. Later folders wait for the timer.
    private bool awaitingFolder;
    // New output is searched for the first prompt this often at most. A program that never shows one, such as an
    // agent, must not cost a look at every frame.
    private const int FirstPromptLooks = 64;
    private int promptLooks;

    internal PaneFooter()
    {
        Name = "PaneFooter";
        Height = BarHeight;
        IsVisible = false;
        Padding = new Thickness(8, 0);
        BorderThickness = new Thickness(0, 1, 0, 0);
        DockPanel.SetDock(this, Dock.Bottom);
        DockPanel.SetDock(git, Dock.Right);
        readings.Children.Add(cpuButton = MetricButton(cpu, cpuGraph, false));
        readings.Children.Add(memoryButton = MetricButton(memory, memoryGraph, true));
        status.IsVisible = false;
        status.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(status, Dock.Right);
        DockPanel.SetDock(readings, Dock.Right);
        folder.Margin = new Thickness(0, 0, 8, 0);
        folder.Tapped += (_, e) =>
        {
            if (lastFolder is null || OpenFolder is null) return;
            e.Handled = true;
            OpenFolder(lastFolder);
        };
        Child = new DockPanel { Children = { readings, status, git, folder } };
        ToolTip.SetTip(cpuButton, "CPU usage as a share of host capacity. Open CPU history.");
        ToolTip.SetTip(memoryButton, "Terminal memory commit. Open memory history.");
        ToolTip.SetTip(git, "Git metadata in the last detected folder or a parent");
        ClipToBounds = true;
        SizeChanged += (_, e) =>
        {
            RenderStatus();
            readings.Spacing = e.NewSize.Width < 360 ? 6 : 12;
            git.MaxWidth = Math.Max(36, e.NewSize.Width * .26);
            RenderFields();
        };
    }

    internal void Bind(PaneFeedback source)
    {
        feedback = source;
        source.Changed += RenderStatus;
        RenderStatus();
    }

    private void RenderStatus()
    {
        status.Text = feedback?.Text;
        status.IsVisible = status.Text is not null;
        readings.IsVisible = !status.IsVisible || Bounds.Width >= 480;
        status.MaxWidth = Math.Max(0, Bounds.Width - 26);
    }

    // Sparklines need this much width. Narrower footers keep the readings as short text.
    private const double GraphMinWidth = 240;

    private void RenderFields()
    {
        var narrow = Bounds.Width is > 0 and < 360;
        var leaf = lastFolder is null ? "" : Path.GetFileName(lastFolder.TrimEnd('\\'));
        folder.Text = narrow && leaf.Length > 0 ? leaf : lastFolder ?? "Folder —";
        git.Text = narrow && branchLabel.StartsWith("Git · ", StringComparison.Ordinal)
            ? branchLabel[6..] : branchLabel;
        git.IsVisible = !options.HasFlag(FooterItems.Git) && branchLabel.Length > 0;
        cpu.Text = narrow ? CompactValue(cpuLabel) : cpuLabel;
        memory.Text = narrow ? CompactValue(peakLabel) : peakLabel;
        cpu.MinWidth = narrow ? 40 : 62;
        memory.MinWidth = narrow ? 40 : 90;
        cpuGraph.IsVisible = memoryGraph.IsVisible = showResourceGraphs && Bounds.Width >= GraphMinWidth;
    }

    // Narrow footers keep only the value: "CPU 0%" becomes "0%" and "Commit 31.8 MiB" becomes "31.8M".
    private static string CompactValue(string label)
    {
        var space = label.IndexOf(' ');
        if (space < 0) return label;
        var value = label[(space + 1)..];
        return value.EndsWith(" MiB", StringComparison.Ordinal) ? value[..^4] + "M"
            : value.EndsWith(" GiB", StringComparison.Ordinal) ? value[..^4] + "G"
            : value.EndsWith(" KiB", StringComparison.Ordinal) ? value[..^4] + "K" : value;
    }

    private Button MetricButton(TextBlock label, FooterSparkline graph, bool isMemory)
    {
        var button = new Button
        {
            Name = label.Name + "Button",
            Background = Brushes.Transparent,
            BorderThickness = default,
            Padding = default,
            MinHeight = 0,
            MinWidth = 0,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 3,
                Children = { label, graph }
            }
        };
        Avalonia.Automation.AutomationProperties.SetName(button, isMemory ? "Open terminal memory history" : "Open terminal CPU history");
        button.Click += (_, _) => OpenMetric?.Invoke(button, isMemory);
        return button;
    }

    internal void UpdateMetrics(IReadOnlyList<TerminalResourceSample> history, long now, ulong? peakBytes = null)
    {
        var latest = history.Count > 0 &&
            ResourceFreshness.IsCurrent(history[^1].Timestamp, now)
            ? history[^1] : (TerminalResourceSample?)null;
        cpuLabel = latest?.CpuBasisPoints is int cpuBasis
            ? $"CPU {ResourceFormatting.Percent(cpuBasis)}" : "CPU —";
        peakLabel = latest?.CurrentCommitBytes is ulong commit
            ? $"Commit {MiB(commit)}" : peakBytes is ulong peak ? $"Peak {MiB(peak)}" : "Peak —";
        RenderFields();
        if (ShowResourceGraphs)
        {
            cpuGraph.Update(history);
            memoryGraph.Update(history);
        }
    }

    private static string MiB(ulong bytes) => ResourceFormatting.Memory(ResourceReading<ulong>.Known(bytes));

    private static TextBlock Field(string name) => new()
    {
        Name = name, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    internal void SetTheme(TerminalTheme theme)
    {
        Background = Brush.Parse(theme.Surface);
        BorderBrush = Brush.Parse(theme.Border);
        folder.Foreground = cpu.Foreground = memory.Foreground = Brush.Parse(theme.Muted);
        cpuGraph.SetColor(Brush.Parse(theme.Accent));
        memoryGraph.SetColor(Brush.Parse(theme.Muted));
        status.Foreground = git.Foreground = Brush.Parse(theme.Accent);
    }

    internal void Update(SessionController owner, FooterItems hidden, bool sample)
    {
        options = hidden;
        var current = owner.Current;
        var key = (owner.Generation, current?.Id ?? Guid.Empty);
        if (identity != key)
        {
            identity = key;
            feedback?.Reset();
            lastFolder = null;
            folder.Cursor = null;
            awaitingFolder = KnownShells.Find(current?.Shell ?? "")?.Prompt is ShellPrompt.PowerShell or ShellPrompt.Cmd;
            promptLooks = 0;
            cpuGraph.Update([]);
            memoryGraph.Update([]);
            branchLabel = "";
            cpuLabel = "CPU —";
            peakLabel = "Peak —";
            RenderFields();
            ToolTip.SetTip(folder, "Waiting for a standard shell prompt");

        }
        IsVisible = hidden != FooterItems.All && current is { Exited: false };
        if (!IsVisible || current is null) return;
        folder.IsVisible = !hidden.HasFlag(FooterItems.Folder);
        git.IsVisible = !hidden.HasFlag(FooterItems.Git) && !string.IsNullOrEmpty(git.Text);
        cpuButton.IsVisible = !hidden.HasFlag(FooterItems.Cpu);
        memoryButton.IsVisible = !hidden.HasFlag(FooterItems.Memory);
        var first = awaitingFolder && !hidden.HasFlag(FooterItems.Folder) &&
            TerminalFolders.Suggest(current.Shell, owner.Frame, allowWrap: true) is not null;
        if (!(sample || first) || sampling || Parent is not Control { IsEffectivelyVisible: true } ||
            this.GetVisualRoot() is not (Window { WindowState: not WindowState.Minimized } and IWorkspaceWindow)) return;
        if (first) awaitingFolder = false;
        _ = SampleAsync(owner, current, hidden);
    }

    /// <summary>New output can be the first prompt, which is shown without waiting for the timer.</summary>
    internal void OutputArrived(SessionController owner)
    {
        if (!awaitingFolder || !IsVisible) return;
        if (++promptLooks > FirstPromptLooks) awaitingFolder = false;
        else Update(owner, options, sample: false);
    }

    private async Task SampleAsync(SessionController owner, SessionInfo session, FooterItems hidden)
    {
        sampling = true;
        var key = identity;
        bool Current() => key == identity && owner.Generation == key.Owner && owner.Current?.Id == key.Id &&
            this.GetVisualRoot() is IWorkspaceWindow;
        try
        {
            if (!Current() || (hidden & (FooterItems.Folder | FooterItems.Git)) == (FooterItems.Folder | FooterItems.Git)) return;
            var hint = TerminalFolders.Suggest(session.Shell, owner.Frame, allowWrap: true);
            var path = hint ?? lastFolder;
            if (path is null) return;
            var branch = await Task.Run(() => Inspect(path, !hidden.HasFlag(FooterItems.Git)));
            if (!Current() || branch is null) return;
            if (!string.Equals(path, lastFolder, StringComparison.OrdinalIgnoreCase)) FolderChanged?.Invoke(path);
            lastFolder = path;
            branchLabel = branch;
            RenderFields();
            if (OpenFolder is not null) folder.Cursor ??= new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(folder, OpenFolder is null ? $"Last detected shell folder · {path}" : $"Open in Files · {path}");
            ToolTip.SetTip(git, branch);
        }
        finally { sampling = false; }
    }

    // A shell prompt is untrusted. Never invoke git, load config or follow worktree pointers.
    internal static string? Inspect(string path, bool git)
    {
        if (!RecoveryFolder.IsAvailable(path)) return null;
        if (!git) return "";
        try
        {
            for (var dir = new DirectoryInfo(path); dir is not null; dir = dir.Parent)
            {
                var metadata = Path.Combine(dir.FullName, ".git");
                if (File.Exists(metadata)) return "Git";
                if (!Directory.Exists(metadata)) continue;
                if (!RecoveryFolder.IsAvailable(metadata)) return "";
                var head = new FileInfo(Path.Combine(metadata, "HEAD"));
                if (!head.Exists || (head.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0 ||
                    head.Length is < 1 or > 1024) return "Git";
                using var file = new FileStream(head.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                Span<byte> data = stackalloc byte[1024];
                var text = System.Text.Encoding.UTF8.GetString(data[..file.Read(data)]).TrimEnd('\r', '\n');
                const string prefix = "ref: refs/heads/";
                if (text.StartsWith(prefix, StringComparison.Ordinal) && text.Length > prefix.Length &&
                    !text.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
                    return "Git · " + text[prefix.Length..];
                return text.Length is 40 or 64 && text.All(char.IsAsciiHexDigit) ? "Git · " + text[..7] : "Git";
            }
            return "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "";
        }
    }
}
