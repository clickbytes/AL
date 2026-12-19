using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.Session.Client;

public sealed class SessionClient : IAsyncDisposable
{
    private readonly Lane control;
    private readonly Lane data;
    private readonly Guid client;
    public int OwnerProcessId => control.Owner.Pid;
    public long OwnerStartedUtcTicks => control.Owner.Start;
    public Guid Generation { get; }

    private SessionClient(Lane control, Lane data, Reply hello)
    {
        this.control = control;
        this.data = data;
        client = hello.Client;
        Generation = hello.Generation;
    }

    public static async Task<SessionClient> OpenAsync(CancellationToken ct)
    {
        var setup = new Installation();
        bool Present()
        {
            if (!Mutex.TryOpenExisting(setup.Name, out var existing)) return false;
            existing.Dispose();
            return true;
        }

        return await OwnerConnection.OpenAsync(Present, () => HostLauncher.Start(setup),
            token => PairAsync(setup, token), ct);
    }

    private static async Task<SessionClient> PairAsync(Installation setup, CancellationToken ct)
    {
        Lane? control = null, data = null;
        try
        {
            control = await Lane.ConnectAsync(setup, setup.Control, ct);
            var hello = await control.CallAsync(new("hello", Guid.NewGuid(), default, default), ct);
            data = await Lane.ConnectAsync(setup, setup.Data, ct);
            if (data.Owner != control.Owner) throw new IOException("owner_changed");
            var connection = new SessionClient(control, data, hello);
            await data.CallAsync(connection.New("bind"), ct);
            return connection;
        }
        catch
        {
            data?.Dispose();
            control?.Dispose();
            throw;
        }
    }

    private Request New(string op, Guid id = default, long epoch = 0) =>
        new(op, Guid.NewGuid(), Generation, client, id, epoch);

    private static SessionInfo Info(Reply reply) => reply.Info ?? throw new InvalidDataException("missing_session");

    public async Task<string[]> ShellsAsync(CancellationToken ct) =>
        (await control.CallAsync(New("shells"), ct)).Shells ?? throw new InvalidDataException("missing_shells");

    public async Task<SessionInfo[]> ListAsync(CancellationToken ct) =>
        (await control.CallAsync(New("list"), ct)).Sessions ?? throw new InvalidDataException("missing_list");

    public async Task<SessionInfo> CreateAsync(string shell, int columns, int rows, CancellationToken ct) =>
        Info(await control.CallAsync(New("create") with { Text = shell, Columns = columns, Rows = rows }, ct));

    public async Task<SessionInfo> AttachAsync(Guid id, CancellationToken ct) =>
        Info(await control.CallAsync(New("attach", id), ct));

    public async Task<SessionInfo> TakeAsync(Guid id, long epoch, CancellationToken ct) =>
        Info(await control.CallAsync(New("take", id, epoch), ct));

    public async Task<View> ReadAsync(Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New("read", id) with { After = after }, ct);
        return new(Info(reply), reply.Frame);
    }

    public async Task<View> FollowAsync(Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New("follow", id) with { After = after }, ct);
        return new(Info(reply), reply.Frame);
    }

    public Task WriteAsync(Guid id, long epoch, string text, CancellationToken ct) =>
        control.CallAsync(New("write", id, epoch) with { Text = text }, ct);

    public Task ResizeAsync(Guid id, long epoch, int columns, int rows, CancellationToken ct) =>
        control.CallAsync(New("resize", id, epoch) with { Columns = columns, Rows = rows }, ct);

    public Task DetachAsync(Guid id, CancellationToken ct) => control.CallAsync(New("detach", id), ct);

    public Task CloseAsync(Guid id, long epoch, CancellationToken ct) =>
        control.CallAsync(New("close", id, epoch), ct);

    public ValueTask DisposeAsync()
    {
        control.Dispose();
        data.Dispose();
        return ValueTask.CompletedTask;
    }
}
