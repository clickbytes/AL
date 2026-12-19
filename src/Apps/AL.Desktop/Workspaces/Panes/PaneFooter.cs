using System.Diagnostics;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

[Flags]
internal enum FooterItems { Folder = 1, Git = 2, Cpu = 4, Memory = 8, All = 15 }

internal sealed class PaneFooter : Border
{
    private readonly TextBlock status = Field("PaneStatus");
    private readonly StackPanel readings = new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    private PaneFeedback? feedback;
    private readonly TextBlock folder = Field("PaneFolder");
    private readonly TextBlock git = Field("PaneGit");
    private readonly TextBlock cpu = Field("PaneCpu");
    private readonly TextBlock memory = Field("PaneMemory");
    private (Guid Owner, Guid Id) identity;
    private (long Time, long Cpu)? previous;
    private string? lastFolder;
    private bool sampling;
    private FooterItems options;
    private string branchLabel = "";
    private string cpuLabel = "CPU —";
    private string peakLabel = "Peak —";

    internal PaneFooter()
    {
        Name = "PaneFooter";
        Height = 20;
        IsVisible = false;
        Padding = new Thickness(8, 0);
        BorderThickness = new Thickness(0, 1, 0, 0);
        DockPanel.SetDock(this, Dock.Bottom);
        readings.Children.Add(git);
        readings.Children.Add(cpu);
        readings.Children.Add(memory);
        status.IsVisible = false;
        status.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(status, Dock.Right);
        DockPanel.SetDock(readings, Dock.Right);
        folder.Margin = new Thickness(0, 0, 8, 0);
        Child = new DockPanel { Children = { readings, status, folder } };
        ToolTip.SetTip(cpu, "Terminal job CPU usage as a share of host capacity");
        ToolTip.SetTip(memory, "Peak committed memory of this terminal job");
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

    private void RenderFields()
    {
        var narrow = Bounds.Width is > 0 and < 360;
        var leaf = lastFolder is null ? "" : Path.GetFileName(lastFolder.TrimEnd('\\'));
        folder.Text = narrow && leaf.Length > 0 ? leaf : lastFolder ?? "Folder —";
        git.Text = narrow && branchLabel.StartsWith("Git · ", StringComparison.Ordinal)
            ? branchLabel[6..] : branchLabel;
        git.IsVisible = !options.HasFlag(FooterItems.Git) && branchLabel.Length > 0;
        cpu.Text = narrow ? cpuLabel[4..] : cpuLabel;
        memory.Text = narrow ? "↑" + peakLabel[5..] : peakLabel;
    }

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
            previous = null;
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
        cpu.IsVisible = !hidden.HasFlag(FooterItems.Cpu);
        memory.IsVisible = !hidden.HasFlag(FooterItems.Memory);
        if (!sample || sampling || Parent is not Control { IsEffectivelyVisible: true } ||
            this.GetVisualRoot() is not TerminalWindow { WindowState: not WindowState.Minimized }) return;
        _ = SampleAsync(owner, current, hidden);
    }

    private async Task SampleAsync(SessionController owner, SessionInfo session, FooterItems hidden)
    {
        sampling = true;
        var key = identity;
        bool Current() => key == identity && owner.Generation == key.Owner && owner.Current?.Id == key.Id &&
            this.GetVisualRoot() is TerminalWindow;
        try
        {
            if (cpu.IsVisible || memory.IsVisible)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                var data = await owner.ReadResourcesAsync(session.Id, null, null, timeout.Token);
                if (!Current()) { sampling = false; return; }
                var now = Stopwatch.GetTimestamp();
                var ticks = data.TotalCpuTime100ns.Value;
                cpuLabel = ticks is long value && previous is { } prior
                    ? CpuText(value - prior.Cpu, Stopwatch.GetElapsedTime(prior.Time, now), Environment.ProcessorCount)
                    : "CPU —";
                previous = ticks is long total ? (now, total) : null;
                peakLabel = data.PeakJobMemoryBytes.Value.HasValue
                    ? $"Peak {ResourceFormatting.Memory(data.PeakJobMemoryBytes)}" : "Peak —";
                RenderFields();
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException or TimeoutException)
        {
            if (Current()) { previous = null; cpuLabel = "CPU —"; peakLabel = "Peak —"; RenderFields(); }
        }
        try
        {
            if (!Current() || (hidden & (FooterItems.Folder | FooterItems.Git)) == (FooterItems.Folder | FooterItems.Git)) return;
            var hint = TerminalFolders.Suggest(session.Shell, owner.Frame, allowWrap: true);
            var path = hint ?? lastFolder;
            if (path is null) return;
            var branch = await Task.Run(() => Inspect(path, !hidden.HasFlag(FooterItems.Git)));
            if (!Current() || branch is null) return;
            lastFolder = path;
            branchLabel = branch;
            RenderFields();
            ToolTip.SetTip(folder, $"Last detected shell folder · {path}");
            ToolTip.SetTip(git, branch);
        }
        finally { sampling = false; }
    }

    internal static string CpuText(long delta, TimeSpan elapsed, int processors) =>
        delta < 0 || elapsed.Ticks <= 0 || processors <= 0 ? "CPU —" :
        $"CPU {Math.Clamp(100d * delta / elapsed.Ticks / processors, 0, 100):0.#}%";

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
