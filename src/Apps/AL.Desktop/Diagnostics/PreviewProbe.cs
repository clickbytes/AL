using AL.Commands;
using AL.Session.Contracts;
using AL.Workspaces;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AL.Desktop.PreviewSteps;

namespace AL.Desktop;

internal static class PreviewProbe
{
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        int exitCode = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            var controller = window.Controller;
            SessionInfo? session = null;
            try
            {
                if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
                    || instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe"))
                    || !File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe"))) return;
                await controller.StartAsync();
                if (!controller.Connected || controller.Sessions.Count != 0) return;
                // For one step. It only ends a step that hangs: a busy computer can take many seconds to start a program.
                var budget = TimeSpan.FromSeconds(60);
                await PreviewWindowLifecycle.CheckWindowLifecycleAsync(path, budget);
                await window.NewScreenAsync("cmd", null);
                // The pane of the screen holds the connection; the window's own controller never attaches.
                var pane = window.ActiveController;
                var terminal = window.Terminal;
                session = pane.Current;
                if (session is not { CanWrite: true }) return;
                await WaitAsync(() => pane.Frame?.Runs.Any(run => run.Text.Contains('>')) == true, budget);
                await DesktopProbe.DrawAsync(terminal, f => f.Runs.Any(r => r.Text.Contains("FIXTURE READY", StringComparison.Ordinal)),
                    () => terminal.DispatchInputAsync(".\\TerminalFixture.exe A\r"), budget);
                await DesktopProbe.DrawAsync(terminal, f => f.Alternate && f.Runs.Any(r => r.Text.Contains("ready", StringComparison.Ordinal)),
                    () => terminal.DispatchInputAsync("preview\r"), budget);
                await PreviewWorkspace.CheckWorkspaceAsync(window, session.Id, budget);
                await PreviewConsole.CheckAlcAsync(window, budget);
                await PreviewConsole.CheckResourcesAsync(window, budget);
                await PreviewConsole.CheckThemesAsync(window, budget);
                // Only render this test window's control tree, never the desktop or other apps.
                if (window.ActiveController.Frame is not { Alternate: true }) return;
                Capture(window, path);
                exitCode = 0;
            }
            catch (Exception exception)
            {
                try
                {
                    using var failure = new FileStream(path + ".error.txt", FileMode.CreateNew);
                    using var writer = new StreamWriter(failure);
                    writer.WriteLine(exception);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                exitCode = 1;
            }
            finally
            {
                var shown = window.ActiveController;
                if (session is not null && shown.Current is { CanWrite: true } active && active.Id == session.Id)
                    await shown.CloseAsync(active.Id, active.Epoch);
                window.Close();
            }
        };
        return window;
    }
}
