using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using AL.Session.Contracts;
using AL.Session.Transport;

internal static class WireChecks
{
    private const int RequestLimit = 128 * 1024;
    private const int ReplyLimit = 8 * 1024 * 1024;

    internal static async Task RunAsync()
    {
        // tools/r02/test_replacement.py expects the same value: the installer finds a running host by it.
        if (Installation.FolderKey("C:\\Stra\u00dfe\\\u0142\u0131\\al\\") != "92EF2EE7C74B8274E59B28CE")
            throw new InvalidOperationException("the installer would not find this host");
        Console.WriteLine("PASS the installer and the host name a folder alike");

        var request = new Request("list", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Sequence: 3);
        byte[] frame = await SentAsync(request);
        if (await ReadRequestAsync(new MemoryStream(frame)) != request)
            throw new InvalidOperationException("a request changed on the way");
        Console.WriteLine("PASS a request arrives as it was sent");

        if (await ReadRequestAsync(new SingleBytes(frame)) != request)
            throw new InvalidOperationException("a request in single bytes changed on the way");
        Console.WriteLine("PASS a frame that arrives in single bytes is read whole");

        await SizesAsync();
        await BodiesAsync(frame);
        await SendingAsync(request);
    }

    private static async Task SizesAsync()
    {
        // The header alone is there, so a refusal cannot come from the body.
        foreach (int size in new[] { 0, -1, int.MinValue, RequestLimit + 1 })
            await RefusedAsync<InvalidDataException>(() => ReadRequestAsync(Header(size)), "frame_size");
        foreach (int size in new[] { 0, -1, int.MinValue, ReplyLimit + 1 })
            await RefusedAsync<InvalidDataException>(() => ReadReplyAsync(Header(size)), "frame_size");
        // At the limit the size is accepted, and the missing body is what fails.
        await RefusedAsync<EndOfStreamException>(() => ReadRequestAsync(Header(RequestLimit)));
        await RefusedAsync<EndOfStreamException>(() => ReadReplyAsync(Header(ReplyLimit)));
        Console.WriteLine("PASS frame sizes outside the limits are refused");
    }

    private static async Task BodiesAsync(byte[] frame)
    {
        await RefusedAsync<EndOfStreamException>(() => ReadRequestAsync(new MemoryStream(frame[..(frame.Length / 2)])));
        await RefusedAsync<EndOfStreamException>(() => ReadRequestAsync(new MemoryStream(frame[..2])));
        foreach (string body in new[] { " ", "{}", "[]", "{" })
            await RefusedAsync<JsonException>(() => ReadRequestAsync(Frame(body)));
        await RefusedAsync<InvalidDataException>(() => ReadRequestAsync(Frame("null")), "empty_frame");
        await RefusedAsync<InvalidDataException>(() => ReadReplyAsync(Frame("null")), "empty_frame");

        string json = Encoding.UTF8.GetString(frame, 4, frame.Length - 4);
        await RefusedAsync<JsonException>(() => ReadRequestAsync(Frame(json[..^1] + ",\"Unknown\":1}")));
        Console.WriteLine("PASS cut, empty, null and unknown content is refused");
    }

    private static async Task SendingAsync(Request request)
    {
        var sink = new MemoryStream();
        await RefusedAsync<InvalidDataException>(() => Wire.SendAsync(sink,
            request with { Text = new string('x', RequestLimit) }, CancellationToken.None), "frame_size");
        var reply = new Reply(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Error: new string('x', ReplyLimit));
        await RefusedAsync<InvalidDataException>(() => Wire.SendAsync(sink, reply, CancellationToken.None), "frame_size");
        if (sink.Length != 0) throw new InvalidOperationException("a part of a refused frame was sent");
        Console.WriteLine("PASS a value over the limit is not sent");
    }

    private static async Task<byte[]> SentAsync(Request request)
    {
        var pipe = new MemoryStream();
        await Wire.SendAsync(pipe, request, CancellationToken.None);
        return pipe.ToArray();
    }

    private static Task<Request> ReadRequestAsync(Stream pipe) => Wire.ReadRequestAsync(pipe, CancellationToken.None);

    private static Task<Reply> ReadReplyAsync(Stream pipe) => Wire.ReadReplyAsync(pipe, CancellationToken.None);

    private static MemoryStream Header(int size)
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, size);
        return new(header);
    }

    private static MemoryStream Frame(string body)
    {
        byte[] payload = Encoding.UTF8.GetBytes(body);
        var stream = new MemoryStream();
        stream.Write(Header(payload.Length).ToArray());
        stream.Write(payload);
        stream.Position = 0;
        return stream;
    }

    private static async Task RefusedAsync<T>(Func<Task> read, string? message = null) where T : Exception
    {
        try { await read(); }
        catch (T e) when (message is null || e.Message == message) { return; }
        throw new InvalidOperationException($"expected {typeof(T).Name} {message}");
    }

    private sealed class SingleBytes(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], ct);
    }
}
