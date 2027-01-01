using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

// Reads run independently of serialized commands. A reply is only valid for the
// exact attachment that issued it, even when reattaching to the same process.
internal sealed class SessionOutputFollower(SessionConnection host, AttachmentState state,
    Action changed, Action outputChanged, Action<string> setMessage, SessionReport report,
    Action resetAttachment,
    Func<Connection, Exception, Task> lost, Func<Guid, Task> ended)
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
                if (view.Session.Exited)
                {
                    // The last output is still worth showing while the host is asked about the end.
                    if (state.Apply(view)) outputChanged();
                    await ended(attached.Id);
                    continue;
                }
                bool outputOnly = view.Frame is { Gap: false } && state.Frame is not null &&
                    attached == view.Session && state.Offset >= 0;
                if (!state.Apply(view)) continue;
                if (outputOnly)
                {
                    outputChanged();
                    continue;
                }
                if (attached.CanWrite != view.Session.CanWrite || attached.Epoch != view.Session.Epoch)
                    setMessage(view.Session.CanWrite ? "You can type now" : "Another window has control. This pane is read-only.");
                if (view.Frame is { Gap: true })
                    report("Some output was missed. Screen restored from the host.", NoticeSeverity.Warning);
                if (attached != state.Current || view.Frame is not null)
                    changed();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (InvalidOperationException exception) when (exception.Message is SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited or SessionErrorCodes.NotAttached or SessionErrorCodes.SessionMissing)
            {
                // Nothing is wrong while this connection leaves. The loop ends when the host has answered.
                if (state.Leaving) await Task.Delay(20, CancellationToken.None);
                else if (active == host.Current && ReferenceEquals(attached, state.Current))
                {
                    if (exception.Message == SessionErrorCodes.NotAttached)
                    {
                        resetAttachment();
                        report("This terminal is no longer connected to the pane.", NoticeSeverity.Warning);
                    }
                    else await ended(attached.Id);
                }
            }
            catch (SessionProtocolException failure)
            {
                if (active == host.Current && ReferenceEquals(attached, state.Current))
                {
                    resetAttachment();
                    report(SessionFailure.DescribeProtocol(failure.Code), NoticeSeverity.Failure);
                }
            }
            catch (Exception exception) when (SessionCallFailure.Classify(exception, token) == SessionCallFailureKind.ConnectionLost)
            {
                if (active != host.Current) continue;
                await lost(active, exception);
                // Reattachment can finish while this follower is still running.
                // Its replacement connection needs this loop to read the next frame.
                if (active == host.Current) return;
            }
            catch (Exception failure)
            {
                if (active == host.Current && ReferenceEquals(attached, state.Current))
                    resetAttachment();
                UiFailureReporter.Report(failure, "Read terminal output");
            }
        }
    }
}
