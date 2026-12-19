using System.Diagnostics;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

// Run only inside the isolated test bundle. Measure until the marker is actually painted.
internal static class ListingProbe
{
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")))
            throw new InvalidOperationException("Listing probe requires the lab bundle.");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("N"));
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true) { Width = 1800, Height = 980, ShowInTaskbar = false };
        var exit = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exit);
        window.Opened += async (_, _) =>
        {
            var control = window.Controller;
            var view = window.Terminal;
            var timeout = TimeSpan.FromSeconds(30);
            try
            {
                await using var report = new StreamWriter(new FileStream(path, FileMode.CreateNew)) { AutoFlush = true };
                int count = Environment.GetEnvironmentVariable("AL_PROBE_LISTING_SIZE") == "8000" ? 8000 : 800;
                var files = Directory.CreateTempSubdirectory("al-listing-");
                try
                {
                    for (int i = 0; i < count; i++) File.WriteAllBytes(Path.Combine(files.FullName, $"item-{i:D4}.txt"), []);
                    await control.StartAsync();
                    await DesktopProbe.DrawAsync(view, frame => frame.Runs.Any(r => r.Text.TrimEnd().EndsWith('>')),
                        () => control.CreateAsync("pwsh", view.GridSize), timeout);
                    var folder = files.FullName.Replace("'", "''");
                    await DesktopProbe.DrawAsync(view, frame => Line(frame, "LS-READY") is not null,
                        () => view.DispatchInputAsync($"Set-Location -LiteralPath '{folder}'; Write-Host ('LS-'+'READY')\r"), timeout);
                    using var gui = Process.GetCurrentProcess();
                    using var host = Process.GetProcessById(control.OwnerProcessId);
                    using var shell = Process.GetProcessById(control.Current!.ProcessId);
                    report.WriteLine($"files={count} grid={view.GridSize.Columns}x{view.GridSize.Rows} logicalCPUs={Environment.ProcessorCount}");
                    report.WriteLine("case,submit_to_draw_ms,shell_wall_ms,shell_cpu_ms,host_cpu_ms,gui_cpu_ms,draws,bytes");
                    int sample = 0;
                    foreach (var mode in new[] { "ls", "ls", "ls", "ls", "ls", "ls", "plain", "plain", "plain", "enum",
                        "names", "names", "names", "batch", "batch", "batch" })
                    {
                        await Task.Delay(180);
                        var command = mode switch
                        {
                            "ls" => "ls | Out-Default",
                            "enum" => "ls | Out-Null",
                            "names" => "ls -Name | Out-Default",
                            "batch" => "[Console]::WriteLine((ls -Name) -join [Environment]::NewLine)",
                            _ => $"[Console]::Write(('0123456789' * 8 + [Environment]::NewLine) * {count})"
                        };
                        var marker = $"LS-DONE-{++sample}=";
                        var input = $"$sw=[Diagnostics.Stopwatch]::StartNew(); {command}; [Console]::WriteLine(('LS-'+'DONE-{sample}='+$sw.ElapsedMilliseconds))\r";
                        shell.Refresh();
                        host.Refresh();
                        gui.Refresh();
                        var pidCpu = shell.TotalProcessorTime;
                        var hostCpu = host.TotalProcessorTime;
                        var guiCpu = gui.TotalProcessorTime;
                        var offset = control.Frame!.Offset;
                        int draws = 0;
                        var result = await DesktopProbe.DrawAsync(view, f =>
                        {
                            Interlocked.Increment(ref draws);
                            return Line(f, marker) is not null;
                        }, () => view.DispatchInputAsync(input), timeout);
                        shell.Refresh();
                        host.Refresh();
                        gui.Refresh();
                        var duration = long.Parse(Line(result.Frame, marker)![marker.Length..]);
                        report.WriteLine(FormattableString.Invariant($"{mode},{result.Milliseconds:F1},{duration},{(shell.TotalProcessorTime-pidCpu).TotalMilliseconds:F1},{(host.TotalProcessorTime-hostCpu).TotalMilliseconds:F1},{(gui.TotalProcessorTime-guiCpu).TotalMilliseconds:F1},{draws},{result.Frame.Offset-offset}"));
                        if (mode is "ls" or "names" or "batch" && !result.Frame.Runs.Any(r => r.Text.Contains($"item-{count-1:D4}.txt")))
                            throw new InvalidOperationException("Final directory entry missing.");
                    }
                    exit = 0;
                }
                catch (Exception e) { report.WriteLine(e); }
                finally
                {
                    if (control.ActiveWriter is { } active) await control.CloseAsync(active.Id, active.Epoch);
                    for (int i = 0; i < count; i++) File.Delete(Path.Combine(files.FullName, $"item-{i:D4}.txt"));
                    files.Delete();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                exit = 1;
            }
            finally
            {
                window.Close();
            }
        };
        return window;
    }

    private static string? Line(TerminalFrame frame, string prefix) => frame.Runs
        .Where(run => run.Text.Contains(prefix, StringComparison.Ordinal))
        .Select(run => PerformanceProbe.TextAt(frame, run.Row).Trim())
        .FirstOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal));
}
