using AL.Contracts;
using Modules;
using System.Text.Json;

namespace AL.Runtime.ConsoleApi;

internal static class Input
{
    internal const int Limit = 4096;
    private static readonly TerminalJson Json = new(new JsonSerializerOptions(TerminalJson.Default.Options)
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 8
    });

    // A one-shot CLI can exit while a blocked console read is outstanding.
    // The background reader owns the stream through EOF or process teardown.
    // Never use this technique to cancel reads in a long-lived broker.
    internal static Task<CountCells> ReadAsync(CancellationToken token) =>
        Task.Factory.StartNew(() => ReadConsole(token), token, TaskCreationOptions.LongRunning,
            TaskScheduler.Default).WaitAsync(token);

    private static CountCells ReadConsole(CancellationToken token)
    {
        using var source = Console.OpenStandardInput();
        byte[] buffer = new byte[Limit + 1];
        int total = 0;
        while (total < buffer.Length)
        {
            token.ThrowIfCancellationRequested();
            int read = source.Read(buffer.AsSpan(total));
            if (read == 0) break;
            total += read;
        }
        token.ThrowIfCancellationRequested();
        if (total > Limit) throw new ModuleError("input_too_large");
        return Parse(buffer.AsSpan(0, total));
    }

    private static CountCells Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("\uFEFF"u8)) bytes = bytes[3..];
        try
        {
            return JsonSerializer.Deserialize(bytes, Json.CountCells) ?? throw new ModuleError("invalid_json");
        }
        catch (JsonException) { throw new ModuleError("invalid_json"); }
    }
}
