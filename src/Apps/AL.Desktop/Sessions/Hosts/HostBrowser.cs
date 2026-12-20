using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AL.Desktop;

internal sealed record HostEntry(int Pid, string Label, int[] Shells, bool CanOpen, long? StartUtcTicks = null)
{
    internal HostIdentity Identity => new(Pid, StartUtcTicks);
    internal bool CanLaunch => CanOpen && StartUtcTicks is > 0;
}

internal static class HostBrowser
{
    internal static async Task<HostEntry[]> ListAsync()
    {
        var root = Checkout();
        var output = await RunAsync(root, null).ConfigureAwait(false);
        return Parse(output, Path.Combine(root, "artifacts"));
    }

    internal static async Task OpenAsync(int pid, long? startUtcTicks = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pid);
        if (startUtcTicks is not > 0)
            throw new InvalidOperationException("The selected host does not have a start time. Refresh the host list.");
        await RunAsync(Checkout(), (pid, startUtcTicks.Value)).ConfigureAwait(false);
    }

    private static string Checkout()
    {
        if (!OperatingSystem.IsWindows() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE")))
            throw new InvalidOperationException("Open the default Windows Desktop with run.ps1 to browse hosts.");
        var app = new DirectoryInfo(AppContext.BaseDirectory);
        var artifacts = app.Parent?.Parent;
        if (artifacts?.Parent is not { } root ||
            !artifacts.Name.Equals("artifacts", StringComparison.OrdinalIgnoreCase) ||
            !(app.Name.Equals("app", StringComparison.OrdinalIgnoreCase) ||
                app.Parent!.Name.Equals("session-runtime", StringComparison.OrdinalIgnoreCase)) ||
            !File.Exists(Path.Combine(root.FullName, "run.ps1")) ||
            !File.Exists(Path.Combine(root.FullName, "tools", "r02", "hosts.ps1")))
            throw new InvalidOperationException("Start Desktop from the checkout with run.ps1 to browse hosts.");
        return root.FullName;
    }

    private static async Task<string> RunAsync(string root, (int Pid, long StartUtcTicks)? target)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-File" }
        };
        if (target is { } host)
        {
            // The launcher repeats owner, image pin and checkout checks immediately before starting Desktop.
            start.ArgumentList.Add(Path.Combine(root, "run.ps1"));
            start.ArgumentList.Add("-ReconnectHost");
            start.ArgumentList.Add(host.Pid.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add("-ExpectedHostStartUtcTicks");
            start.ArgumentList.Add(host.StartUtcTicks.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add("-Detach");
        }
        else
        {
            start.ArgumentList.Add(Path.Combine(root, "tools", "r02", "hosts.ps1"));
            start.ArgumentList.Add("-Json");
            start.ArgumentList.Add("-Browser");
            start.RedirectStandardOutput = true;
            start.StandardOutputEncoding = Encoding.UTF8;
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Windows PowerShell.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            var output = target.HasValue ? "" : await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new InvalidOperationException(target.HasValue
                    ? "Could not open this host. Refresh the list and check the matching Desktop installation."
                    : "Could not load hosts. Check run.ps1 -ListHosts in this checkout.");
            return output;
        }
        catch (OperationCanceledException)
        {
            // Never terminate a Desktop process or its terminals on launcher timeout.
            if (!process.HasExited) process.Kill(entireProcessTree: false);
            throw new TimeoutException("Host lookup timed out. Refresh the list.");
        }
    }

    internal static HostEntry[] Parse(string output, string artifacts)
    {
        using var document = JsonDocument.Parse(output);
        var entries = new List<HostEntry>();
        foreach (var row in document.RootElement.EnumerateArray())
        {
            if (!row.GetProperty("DefaultOwner").GetBoolean() ||
                row.GetProperty("Kind").GetString() is not ("app" or "runtime")) continue;
            var app = new DirectoryInfo(row.GetProperty("AppDirectory").GetString()!);
            var stage = app.Parent;
            if (stage?.Parent is not { } folder || !folder.FullName.Equals(artifacts, StringComparison.OrdinalIgnoreCase))
                continue;
            var desktop = row.GetProperty("DesktopPath").GetString();
            var verified = row.GetProperty("HostVerified").GetBoolean() && !string.IsNullOrWhiteSpace(desktop) &&
                app.FullName.Equals(Path.GetDirectoryName(desktop), StringComparison.OrdinalIgnoreCase);
            var label = row.GetProperty("Kind").GetString() == "runtime"
                ? $"Release · {app.Name[..Math.Min(8, app.Name.Length)]}"
                : stage.Name;
            entries.Add(new HostEntry(row.GetProperty("HostPid").GetInt32(), label,
                row.GetProperty("ShellPids").EnumerateArray().Select(value => value.GetInt32()).ToArray(), verified,
                row.TryGetProperty("HostStartUtcTicks", out var started) ? started.GetInt64() : null));
        }
        return entries.ToArray();
    }
}
