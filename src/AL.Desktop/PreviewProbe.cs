using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;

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
            var terminal = window.Terminal;
            SessionInfo? session = null;
            try
            {
                if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
                    || instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe"))
                    || !File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe"))) return;
                await controller.StartAsync();
                if (!controller.Connected || controller.Sessions.Count != 0) return;
                var budget = TimeSpan.FromSeconds(10);
                await DesktopProbe.DrawAsync(terminal, f => f.Runs.Any(r => r.Text.Contains('>')), async () =>
                {
                    await controller.CreateAsync("cmd", terminal.GridSize);
                    session = controller.Current;
                }, budget);
                if (session is not { CanWrite: true }) return;
                await DesktopProbe.DrawAsync(terminal, f => f.Runs.Any(r => r.Text.Contains("FIXTURE READY", StringComparison.Ordinal)),
                    () => terminal.DispatchInputAsync(".\\TerminalFixture.exe A\r"), budget);
                await DesktopProbe.DrawAsync(terminal, f => f.Alternate && f.Runs.Any(r => r.Text.Contains("ready", StringComparison.Ordinal)),
                    () => terminal.DispatchInputAsync("preview\r"), budget);
                // Only render this test window's control tree, never the desktop or other apps.
                if (controller.Frame is not { Alternate: true }) return;
                var view = window;
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)view.Bounds.Width, (int)view.Bounds.Height),
                    new Vector(96, 96));
                bitmap.Render(view);
                using var output = new FileStream(path, FileMode.CreateNew);
                bitmap.Save(output);
                exitCode = 0;
            }
            catch (Exception) { exitCode = 1; }
            finally
            {
                if (session is not null) await controller.CloseAsync(session.Id, session.Epoch);
                window.Close();
            }
        };
        return window;
    }
}
