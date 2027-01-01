using AL.Session.Contracts;

namespace AL.Desktop;

// Data and control replies can arrive in either order. The current attachment owns both cursors.
internal sealed class AttachmentState
{
    internal SessionInfo? Current { get; private set; }
    internal TerminalFrame? Frame { get; private set; }
    internal TerminalSignals Signals { get; private set; } = TerminalSignals.None;
    internal (int Columns, int Rows)? Size { get; set; }
    /// <summary>Between the request to leave and its answer the host may already refuse a read.</summary>
    internal bool Leaving { get; set; }
    private long frameEpoch;
    internal bool Ready => Current is { CanWrite: true, Exited: false } session &&
        Frame is not null && session.Epoch == frameEpoch;
    internal long Offset => Current?.Epoch == frameEpoch ? Frame?.Offset ?? -1 : -1;

    internal void Reset(SessionInfo? session = null)
    {
        Current = session;
        Frame = null;
        Signals = TerminalSignals.None;
        Size = null;
        frameEpoch = 0;
    }

    internal bool Apply(View view)
    {
        if (Current is not { } current || view.Session.Id != current.Id ||
            view.Session.Epoch < current.Epoch ||
            (Frame is not null && view.Frame is not null && view.Frame.Offset < Frame.Offset))
            return false;
        if (view.Session.Epoch != current.Epoch || view.Session.CanWrite != current.CanWrite)
            Size = null;
        Current = view.Session;
        if (view.Signals is { } signals) Signals = signals;
        if (view.Frame is { } next)
        {
            Frame = next;
            frameEpoch = Current.Epoch;
        }
        return true;
    }
}
