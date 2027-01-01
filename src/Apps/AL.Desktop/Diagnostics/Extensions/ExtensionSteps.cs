using System.Diagnostics;
using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal static class ExtensionSteps
{
    internal static Guid Generation(ExtensionControlResult result) =>
        result is { Generation: { } generation, ProcessId: > 0 } && generation != Guid.Empty
            ? generation : throw new InvalidOperationException("No valid worker identity.");

    internal static Process WorkerProcess(ExtensionControlResult result, ExtensionPackage package)
    {
        var process = Process.GetProcessById(result.ProcessId!.Value);
        try
        {
            Require(string.Equals(process.MainModule?.FileName, package.Registration.ExecutablePath,
                StringComparison.OrdinalIgnoreCase), "expected fixture process image");
            return process;
        }
        catch { process.Dispose(); throw; }
    }

    internal static int CountFixtureProcesses(ExtensionPackage package)
    {
        var exact = 0;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(package.Registration.ExecutablePath)))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, package.Registration.ExecutablePath,
                        StringComparison.OrdinalIgnoreCase)) exact++;
                }
                catch (Exception failure) when (failure is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return exact;
    }

    internal static async Task StatusAsync(SessionClient client, Guid generation, CancellationToken token)
    {
        var status = await client.InvokeExtensionAsync(generation, "fixture.status", [], token);
        Require(status.Generation == generation && status.Payload is { } bytes &&
            bytes.AsSpan().SequenceEqual("ready"u8), "stateless read-only query");
    }

    internal static async Task EchoTerminalAsync(SessionClient client, SessionInfo terminal, string marker,
        CancellationToken token)
    {
        await client.WriteAsync(terminal.Id, terminal.Epoch, $"echo {marker}\r", token);
        try
        {
            while (true)
            {
                var view = await client.ReadAsync(terminal.Id, -1, token);
                if (view.Frame?.Runs.GroupBy(run => run.Row).Any(row => string.Concat(row.OrderBy(run => run.Column)
                    .Select(run => run.Text)).Trim() == marker) == true) return;
                await Task.Delay(25, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new TimeoutException($"No terminal response for {marker}.");
        }
    }

    internal static async Task RejectAsync(Func<Task> action, string error)
    {
        try { await action(); }
        catch (InvalidOperationException failure)
        {
            if (failure.Message == error) return;
            throw new InvalidOperationException($"Expected {error}, received {failure.Message}.", failure);
        }
        throw new InvalidOperationException($"Expected {error}.");
    }

    internal static void Require(bool condition, string checkpoint)
    {
        if (!condition) throw new InvalidOperationException(checkpoint);
    }
}
