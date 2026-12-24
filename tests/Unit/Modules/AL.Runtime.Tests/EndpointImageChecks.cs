using AL.Runtime.Broker;
using Modules;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;

/// <summary>
/// The endpoint takes its own executable as the expected image of a peer. The checks therefore run in a copy
/// of this program, whose executable they may rename.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class EndpointImageChecks
{
    private const string Executable = "AL.Runtime.Tests.exe";

    internal static async Task Run(CancellationToken ct)
    {
        string root = Directory.CreateTempSubdirectory("al-endpoint-").FullName;
        string copy = Directory.CreateDirectory(Path.Combine(root, "copy")).FullName;
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory))
            File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));

        string junction = Path.Combine(root, "junction");
        await RunAsync("cmd.exe", ct, "/c", "mklink", "/J", junction, copy, ">nul");
        try { await RunAsync(Path.Combine(junction, Executable), ct, "--endpoint-check", "reached"); }
        finally { Directory.Delete(junction); }
        await RunAsync(Path.Combine(copy, Executable), ct, "--endpoint-check", "renamed");

        Directory.Delete(root, recursive: true);
        Console.WriteLine("PASS endpoint accepts its executable through a junction and judges a peer by the current file name");
    }

    /// <summary>The copy: accepts a child of its own executable and checks who it is.</summary>
    internal static async Task CheckAsync(bool renamed, CancellationToken ct)
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        using var pipe = new NamedPipeServerStream(endpoint.Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            Endpoint.Options);
        var accept = pipe.WaitForConnectionAsync(ct);
        using var child = Start(endpoint.Executable, "--endpoint-peer", endpoint.Name);
        try
        {
            await accept;
            if (renamed)
            {
                File.Move(endpoint.Executable, endpoint.Executable + ".old");
                File.Copy(endpoint.Executable + ".old", endpoint.Executable);
            }
            string answer = "accepted";
            try { using var peer = endpoint.Authenticate(pipe); }
            catch (ModuleError e) { answer = e.Message; }
            string expected = renamed ? "unknown_peer" : "accepted";
            if (answer != expected) throw new Exception($"Endpoint peer: expected {expected}, got {answer}");
        }
        finally
        {
            pipe.Dispose();
            await child.WaitForExitAsync(ct);
        }
    }

    /// <summary>The child: stays until the other end closes.</summary>
    internal static async Task ConnectAsync(string name, CancellationToken ct)
    {
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Endpoint.Options);
        await pipe.ConnectAsync(ct);
        _ = await pipe.ReadAsync(new byte[1], ct);
    }

    private static Process Start(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return Process.Start(start) ?? throw new Exception("No process");
    }

    private static async Task RunAsync(string program, CancellationToken ct, params string[] arguments)
    {
        using var process = Start(program, arguments);
        var error = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0)
            throw new Exception($"{program} {string.Join(' ', arguments)} failed, folders kept: {await error}");
    }
}
