using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;


namespace AL.Desktop;

internal static class ResourceInspector
{
    internal static async Task<string> ShowAsync(PaneWorkspaceWindow owner, SessionController controller, IBrush surface, IBrush text)
    {
        if (controller.Current is not { } session) return "The selected session is unavailable.";
        var generation = controller.Generation;
        var state = new TextBlock { Foreground = text, TextWrapping = TextWrapping.Wrap, Name = "InspectedSessionState" };
        var values = new TextBlock { Foreground = text, FontSize = WorkspaceStyle.FontSize, TextWrapping = TextWrapping.Wrap };
        var reload = WorkspaceButtonStyle.CreateOutline("Refresh", text, text);
        WorkspaceButtonStyle.SetIcon(reload, WorkspaceIcon.Refresh);
        var done = WorkspaceButtonStyle.CreateOutline("Close", text, text);
        var dialog = new Window
        {
            Title = $"Terminal resources · PID {session.ProcessId}",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = owner.ActualThemeVariant,
            Background = surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 12,
                Children =
                {
                    state, values, new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8, Children = { reload, done }
                    }
                }
            }
        };
        using var lifetime = new CancellationTokenSource();
        long revision = 0;
        var sampling = false;
        var wasListed = false;
        bool IsAttached() => controller.Generation == generation && controller.Current is { } current &&
            current.Id == session.Id && current.StartedUtcTicks == session.StartedUtcTicks && !current.Exited;
        void RefreshState()
        {
            var attached = IsAttached();
            var hostAvailable = controller.Connected && controller.Generation == generation;
            if (hostAvailable && controller.Sessions.Any(item => item.Id == session.Id))
                wasListed = true;
            var ended = hostAvailable && !attached && wasListed && !controller.Sessions.Any(item => item.Id == session.Id);
            var status = DescribeSession(ended ? session with { Exited = true } : session,
                controller.Generation == generation && controller.Current?.Id == session.Id ? controller.Current : null,
                hostAvailable);
            state.Text = $"{session.Shell} · PID {session.ProcessId}\n{status}";
            reload.IsEnabled = attached && !sampling;
            if (attached) return;
            revision++;
            values.Text = "Resource measurements unavailable.";
        }

        async Task SampleAsync()
        {
            if (!IsAttached() || sampling) return;
            sampling = true;
            RefreshState();
            var requestRevision = revision;
            try
            {
                var snapshot = await controller.ReadResourcesAsync(session.Id, null, null, lifetime.Token);
                if (!lifetime.IsCancellationRequested && revision == requestRevision && IsAttached())
                    values.Text = FormatResources(snapshot);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception exception)
            {
                if (!lifetime.IsCancellationRequested && revision == requestRevision && IsAttached())
                    values.Text = $"Resource measurements unavailable. {exception.Message}";
            }
            finally
            {
                sampling = false;
                if (!lifetime.IsCancellationRequested) RefreshState();
            }
        }
        reload.Click += async (_, _) => await SampleAsync();
        var host = AlDialogHost.For(owner);
        done.IsCancel = true;
        done.Click += (_, _) => host.Close(dialog);
        controller.Changed += RefreshState;
        RefreshState();
        try { await host.ShowAsync<bool>(dialog, owner.DialogTheme, async () => await SampleAsync()); }
        finally
        {
            controller.Changed -= RefreshState;
            lifetime.Cancel();
        }
        return "Resource inspector closed.";
    }

    internal static string DescribeSession(SessionInfo session, SessionInfo? attachment, bool hostAvailable)
    {
        if (session.Exited || attachment?.Exited == true) return "Session ended";
        if (!hostAvailable) return "Session host unavailable";
        if (attachment is null) return "Detached from this view";
        return SessionCpuLimit.IsWriter(attachment, session.Id, attachment.Epoch) ? "In control" : "Read-only observer";
    }

    private static string FormatResources(TerminalResourceSnapshot data)
    {
        return string.Join(Environment.NewLine,
            "Requested",
            $"  CPU {ResourceFormatting.Cpu(data.RequestedCpuBasisPoints)} · Commit {ResourceFormatting.Memory(data.RequestedMemoryBytes)} · Processes {ResourceFormatting.Count(data.RequestedProcesses)}",
            "Applied",
            $"  CPU {ResourceFormatting.Cpu(data.LocalCpuBasisPoints)} · Commit {ResourceFormatting.Memory(data.LocalMemoryBytes)} · Processes {ResourceFormatting.Count(data.LocalProcesses)}",
            "Inherited",
            $"  CPU {ResourceFormatting.Cpu(data.AncestorCpuBasisPoints)} · Commit {ResourceFormatting.Memory(data.AncestorMemoryBytes)} · Processes {ResourceFormatting.Count(data.AncestorProcesses)}",
            "Terminal usage",
            $"  CPU time {ResourceFormatting.Duration(data.TotalCpuTime100ns)}",
            $"  Peak job memory {ResourceFormatting.Memory(data.PeakJobMemoryBytes)}",
            $"  Active processes {ResourceFormatting.Count(data.ActiveProcesses)}",
            "GPU and WSL resource limits: Unsupported");
    }
}
