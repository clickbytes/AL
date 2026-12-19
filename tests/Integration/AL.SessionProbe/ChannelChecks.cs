using AL.Session.Client;
using AL.Session.Transport;
using System.IO.Pipes;
using System.Security.Principal;

namespace AL.SessionProbe;

internal static class ChannelChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        await using var observer = await SessionClient.OpenAsync(ct);
        var setup = new Installation();
        if ((await observer.ListAsync(ct)).Length != 0) throw new InvalidOperationException("fresh_instance");
        using var control = await ConnectAsync(setup, setup.Control, observer.OwnerProcessId, ct);
        var hello = await CallAsync(control, new("hello", Guid.NewGuid(), default, default, Sequence: 1), ct);
        Require(hello.Generation == observer.Generation && hello.Client != default, "generation");
        using var data = await ConnectAsync(setup, setup.Data, observer.OwnerProcessId, ct);
        long sequence = 1;
        Request Next(string op) => new(op, Guid.NewGuid(), hello.Generation, hello.Client, Sequence: ++sequence);
        await CallAsync(data, new("bind", Guid.NewGuid(), hello.Generation, hello.Client, Sequence: 1), ct);

        var valid = Next("create") with { Text = "cmd", Rows = 25, Columns = 80 };
        await CallAsync(control, valid with { Version = 2 }, ct, "unsupported_version");
        await CallAsync(control, valid with { RequestId = Guid.NewGuid(), Sequence = ++sequence,
            Generation = Guid.NewGuid() }, ct, "wrong_identity");
        await CallAsync(control, valid with { RequestId = Guid.NewGuid(), Sequence = ++sequence,
            Client = Guid.NewGuid() }, ct, "wrong_identity");
        await CallAsync(control, Next("read") with { Session = Guid.NewGuid() }, ct, "wrong_channel");
        await CallAsync(data, valid, ct, "wrong_channel");
        Require((await observer.ListAsync(ct)).Length == 0, "effect_before_validation");

        var created = await CallAsync(control, valid with { RequestId = Guid.NewGuid(), Sequence = ++sequence }, ct);
        var info = created.Info ?? throw new InvalidOperationException("missing_session");
        var watch = await observer.AttachAsync(info.Id, ct);
        Require(!watch.CanWrite && watch.Epoch == info.Epoch, "observer");

        // A live process drops only the data pipe. Its command pipe cannot keep the lease.
        data.Dispose();
        long epoch = watch.Epoch;
        for (int i = 0; i < 80 && epoch == watch.Epoch; i++)
        {
            await Task.Delay(25, ct);
            epoch = (await observer.ReadAsync(info.Id, -1, ct)).Session.Epoch;
        }
        Require(epoch == watch.Epoch + 1, "disconnect_epoch");
        var next = await observer.TakeAsync(info.Id, epoch, ct);
        Require(next.CanWrite && next.Epoch == epoch + 1, "disconnect_take");
        await observer.CloseAsync(info.Id, next.Epoch, ct);
        Require((await observer.ListAsync(ct)).Length == 0, "cleanup");
        Console.WriteLine("PASS version generation client channel_control channel_data data_disconnect take close");
    }

    private static async Task<NamedPipeClientStream> ConnectAsync(Installation setup, string name, int owner, CancellationToken ct)
    {
        var stream = new NamedPipeClientStream(".", name, PipeDirection.InOut, Installation.Options,
            TokenImpersonationLevel.Identification);
        try
        {
            await stream.ConnectAsync(ct);
            using var peer = setup.Authenticate(stream);
            Require(peer.Id == owner, "owner");
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static async Task<Reply> CallAsync(Stream pipe, Request request, CancellationToken ct,
        string? expected = null)
    {
        await Wire.SendAsync(pipe, request, ct);
        var reply = await Wire.ReadReplyAsync(pipe, ct);
        Require(reply.RequestId == request.RequestId && reply.Error == expected, "response_" + (reply.Error ?? "success"));
        return reply;
    }

    private static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }
}
