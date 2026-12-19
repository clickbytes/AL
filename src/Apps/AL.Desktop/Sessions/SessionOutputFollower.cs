namespace AL.Desktop;

// Reads run independently of serialized commands. A reply is only valid for the
// exact attachment that issued it, even when reattaching to the same process.
internal sealed class SessionOutputFollower(SessionConnection host, AttachmentState state,
    Action changed, Action outputChanged, Action<string> setMessage, Action resetAttachment,
    Func<Connection, Exception, Task> lost)
{
    internal Task Completion { get; private set; } = Task.CompletedTask;

    internal void Start(CancellationToken token)
    {
        if (Completion.IsCompleted) Completion = FollowAsync(token);
    }

    private async Task FollowAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && state.Current is { } attached && host.Current is { } active)
        {
            try
            {
                var view = await active.ReadAsync(attached.Id, state.Offset, token);
                if (!ReferenceEquals(attached, state.Current) || host.Current != active || token.IsCancellationRequested)
                    continue;
                bool outputOnly = view.Frame is { Gap: false } && state.Frame is not null &&
                    attached == view.Session && state.Offset >= 0;
                if (!state.Apply(view)) continue;
                if (outputOnly)
                {
                    outputChanged();
                    continue;
                }
                if (attached.CanWrite != view.Session.CanWrite || attached.Epoch != view.Session.Epoch)
                    setMessage(view.Session.CanWrite ? "Input control granted" : "Input control moved to another client");
                if (view.Frame is { Gap: true })
                    setMessage("Some output was missed. Screen restored from the host.");
                if (attached != state.Current || view.Frame is not null)
                    changed();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (InvalidOperationException exception) when (exception.Message is "session_closed" or "not_attached" or "session_missing")
            {
                if (ReferenceEquals(attached, state.Current))
                {
                    resetAttachment();
                    setMessage("This session is no longer attached.");
                }
            }
            catch (Exception exception)
            {
                if (active != host.Current) continue;
                await lost(active, exception);
                return;
            }
        }
    }
}
