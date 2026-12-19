using AL.Session.Contracts;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class SessionController : IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly DispatcherTimer timer;
    private Connection? connection;
    private Task follow = Task.CompletedTask;
    private int pendingInputs;
    private readonly AttachmentState state = new();

    public SessionController()
    {
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) => _ = RefreshListAsync();
    }

    public SessionInfo? Current => state.Current;
    public TerminalFrame? Frame => state.Frame;
    public bool CanWrite => state.Ready;
    public IReadOnlyList<SessionInfo> Sessions { get; private set; } = [];
    public IReadOnlyList<string> Shells { get; private set; } = [];
    public bool Connected => connection is not null;
    internal Guid Generation => connection?.Generation ?? default;
    internal int OwnerProcessId => connection?.OwnerProcessId ?? 0;
    internal long OwnerStartedUtcTicks => connection?.OwnerStartedUtcTicks ?? 0;
    public bool Busy { get; private set; }
    internal int PendingInputs => pendingInputs;
    public string Message { get; private set; } = "Connecting to session host…";
    public event Action? Changed;

    public Task StartAsync() => CommandAsync(async token =>
    {
        connection = await Connection.OpenAsync(token);
        try { Shells = await connection.ShellsAsync(token); }
        catch (InvalidOperationException e) when (e.Message is "unknown_op" or "invalid_session")
        {
            // Earlier v1 owners only know the two built-in choices.
            Shells = ["powershell", "cmd"];
        }
        await ListAsync(token);
        SetMessage(Shells.Count == 0 ? "No supported shell found" : "Ready");
        timer.Start();
    });

    public Task CreateAsync(string shell, (int Columns, int Rows) grid) => CommandAsync(async token =>
    {
        await DetachCoreAsync(token);
        Attach(await connection!.CreateAsync(shell, grid.Columns, grid.Rows, token));
        state.Size = grid;
        await ListAsync(token);
    });

    public Task AttachAsync(Guid id) => CommandAsync(async token =>
    {
        if (Current?.Id == id)
            return;
        await DetachCoreAsync(token);
        Attach(await connection!.AttachAsync(id, token));
    });

    public Task TakeAsync() => CommandAsync(async token =>
    {
        if (Current is { Exited: false } session)
        {
            var grant = await connection!.TakeAsync(session.Id, session.Epoch, token);
            var view = await connection.ReadAsync(session.Id, -1, token);
            if (view.Session.Epoch >= grant.Epoch && state.Apply(view))
                SetMessage(CanWrite ? "Input control granted" : "Input control moved to another client");
        }
    });

    public Task DetachAsync() => CommandAsync(DetachCoreAsync);

    public Task CloseAsync(Guid id, long epoch) => CommandAsync(async token =>
    {
        if (Current is { CanWrite: true, Exited: false } session && session.Id == id && session.Epoch == epoch)
        {
            await connection!.CloseAsync(id, epoch, token);
            ResetAttachment();
            await ListAsync(token);
            SetMessage("Session ended");
        }
    });

    public async Task WriteAsync(string text, Guid id, long epoch)
    {
        if (!CanWrite) return;
        if (pendingInputs >= 64)
        {
            SetMessage("Input queue full");
            return;
        }
        pendingInputs++;
        try
        {
            await RunAsync(async token =>
            {
                if (CanWrite && Current is { } active && active.Id == id && active.Epoch == epoch)
                    await connection!.WriteAsync(id, epoch, text, token);
            });
        }
        finally
        {
            pendingInputs--;
        }
    }

    public Task ResizeAsync((int Columns, int Rows) grid)
    {
        if (Current is not { CanWrite: true, Exited: false } origin || state.Size == grid)
            return Task.CompletedTask;
        return RunAsync(async token =>
        {
            if (Current is not { CanWrite: true, Exited: false } active ||
                active.Id != origin.Id || active.Epoch != origin.Epoch || state.Size == grid)
                return;
            await connection!.ResizeAsync(active.Id, active.Epoch, grid.Columns, grid.Rows, token);
            state.Size = grid;
        });
    }

    private async Task RefreshListAsync()
    {
        if (connection is not null && operations.CurrentCount != 0)
            await RunAsync(ListAsync);
    }

    private async Task FollowAsync()
    {
        var token = lifetime.Token;
        while (!token.IsCancellationRequested && Current is { } attached && connection is { } active)
        {
            try
            {
                var view = await active.ReadAsync(attached.Id, state.Offset, token);
                if (!ReferenceEquals(attached, Current) || connection != active || token.IsCancellationRequested)
                    continue;
                if (!state.Apply(view)) continue;
                if (attached.CanWrite != view.Session.CanWrite || attached.Epoch != view.Session.Epoch)
                    SetMessage(view.Session.CanWrite ? "Input control granted" : "Input control moved to another client");
                if (view.Frame is { Gap: true })
                    SetMessage("Some output was missed. Screen restored from the host.");
                if (attached != Current || view.Frame is not null)
                    Changed?.Invoke();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (InvalidOperationException exception) when (exception.Message is "session_closed" or "not_attached" or "session_missing")
            {
                if (ReferenceEquals(attached, Current))
                {
                    ResetAttachment();
                    SetMessage("This session is no longer attached.");
                }
            }
            catch (Exception exception)
            {
                await RunAsync(_ => active == connection ? LostAsync(exception) : Task.CompletedTask);
                return;
            }
        }
    }

    private async Task ListAsync(CancellationToken token)
    {
        var sessions = await connection!.ListAsync(token);
        if (!sessions.SequenceEqual(Sessions))
        {
            Sessions = sessions;
            Changed?.Invoke();
        }
    }

    private async Task DetachCoreAsync(CancellationToken token)
    {
        if (Current is not { } session)
            return;
        await connection!.DetachAsync(session.Id, token);
        ResetAttachment();
        SetMessage("Detached. Session stays open.");
    }

    private void Attach(SessionInfo session)
    {
        ResetAttachment();
        state.Reset(session);
        if (follow.IsCompleted) follow = FollowAsync();
        SetMessage(session.CanWrite ? "Input control granted" : "Watching session");
    }

    private void ResetAttachment()
    {
        state.Reset();
        Changed?.Invoke();
    }

    private async Task CommandAsync(Func<CancellationToken, Task> action)
    {
        if (Busy)
            return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            await RunAsync(action);
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        try
        {
            await operations.WaitAsync(lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        try
        {
            await action(lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (InvalidOperationException exception)
        {
            SetMessage(exception.Message switch
            {
                "stale_epoch" or "observer" => "Input control changed. Take control to resume.",
                "session_closed" or "session_exited" or "session_missing" => "The session has ended.",
                "input_outcome_unknown" => "Input timed out. Check the screen before typing again.",
                "console_unavailable" => "The console package is missing or damaged. Check the installation.",
                "unsupported_shell" or "shell_unavailable" => "This shell is unavailable.",
                "shell_start_failed" => "The host could not start this shell.",
                "session_limit" => "The host has reached its session limit.",
                _ => exception.Message
            });
        }
        catch (Exception exception)
        {
            await LostAsync(exception);
        }
        finally
        {
            operations.Release();
        }
    }

    private async Task LostAsync(Exception exception)
    {
        timer.Stop();
        var lost = connection;
        connection = null;
        Sessions = [];
        Shells = [];
        ResetAttachment();
        SetMessage($"Connection ended · {exception.Message}");
        if (lost is not null)
            await lost.DisposeAsync();
    }

    public void SetMessage(string text)
    {
        Message = text;
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        timer.Stop();
        await lifetime.CancelAsync();
        await follow;
        await operations.WaitAsync();
        if (connection is not null)
            await connection.DisposeAsync();
        operations.Release();
        operations.Dispose();
        lifetime.Dispose();
    }
}
