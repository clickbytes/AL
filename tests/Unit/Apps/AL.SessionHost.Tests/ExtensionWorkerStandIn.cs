using AL.Extensions;

namespace AL.SessionHost.Tests;

/// <summary>
/// This test program also stands in for an extension worker. A file in the package folder, which is the working
/// directory of a worker, names how it behaves.
/// </summary>
internal static class ExtensionWorkerStandIn
{
    internal const string ModeFile = "worker.mode";
    internal const string ProcessFile = "worker.process";

    internal static bool Requested => File.Exists(ModeFile);

    internal static async Task RunAsync()
    {
        var mode = File.ReadAllText(ModeFile);
        File.WriteAllText(ProcessFile, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        var hello = (await ExtensionProtocol.ReadAsync(input)).Message;
        var ack = hello with { Kind = ExtensionMessageKind.HelloAck };
        switch (mode)
        {
            case "silent": await Task.Delay(Timeout.Infinite); break;
            case "exit": return;
            case "not-a-frame": output.Write("not a frame"u8); output.Flush(); break;
            case "other-kind": ack = hello with { Kind = ExtensionMessageKind.Drained }; break;
            case "other-id": ack = ack with { Id = "fixture.other" }; break;
            case "other-version": ack = ack with { Major = ack.Major + 1 }; break;
            case "other-generation": ack = ack with { Generation = Guid.NewGuid() }; break;
        }
        if (mode != "not-a-frame") await ExtensionProtocol.WriteAsync(output, ack);
        while (true)
        {
            var frame = await ExtensionProtocol.ReadAsync(input);
            var message = frame.Message;
            if (message.Kind == ExtensionMessageKind.Drain)
            {
                await ExtensionProtocol.WriteAsync(output, message with { Kind = ExtensionMessageKind.Drained });
                return;
            }
            var result = message with { Kind = ExtensionMessageKind.Result, BinaryLength = 0 };
            if (mode == "old-result") result = result with { Generation = Guid.NewGuid() };
            await ExtensionProtocol.WriteAsync(output, result, frame.Binary);
        }
    }
}
