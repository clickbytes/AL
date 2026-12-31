using AL.Session.Contracts;

namespace AL.Desktop;

internal enum OutputWatchKind { Finished, Failed, Waiting, Literal, Quiet }

internal sealed record OutputWatchRequest(OutputWatchKind Kind, string Literal = "", int Seconds = 0);
internal sealed record WatchResult(string Message, NoticeSeverity Severity);

/// <summary>One-shot rules for reported state transitions, new text and output inactivity.</summary>
internal sealed class OutputWatchCondition
{
    private readonly OutputWatchRequest request;
    private readonly long initialReport;
    private long offset;
    private string[] previous = [];
    private TimeSpan lastOutput;
    private bool sawBusyShell;
    internal bool WatchPrompt => request.Kind == OutputWatchKind.Finished;

    internal WatchResult? CheckIdle(bool? idle)
    {
        if (!WatchPrompt || idle is null) return null;
        if (idle == false) sawBusyShell = true;
        return idle == true && sawBusyShell
            ? new("Shell returned to its prompt. Command exit status unavailable.", NoticeSeverity.Information)
            : null;
    }

    internal OutputWatchCondition(OutputWatchRequest request, TerminalFrame frame, AgentStatus? status, long acceptedUtcTicks)
    {
        this.request = request;
        initialReport = Math.Max(status?.ChangedUtcTicks ?? -1, acceptedUtcTicks);
        offset = frame.Offset;
        if (request.Kind == OutputWatchKind.Literal) previous = OutputRows.Recent(frame);
    }

    internal bool NeedsScan(TerminalFrame? frame) =>
        request.Kind == OutputWatchKind.Literal && frame is not null && frame.Offset > offset;

    internal WatchResult? Check(TerminalFrame? frame, AgentStatus? status, TimeSpan elapsed)
    {
        if (status is not null && status.ChangedUtcTicks > initialReport)
        {
            switch (request.Kind, status.State)
            {
                case (OutputWatchKind.Finished, AgentDisplayState.Done):
                    return new("Program reported completion.", NoticeSeverity.Success);
                case (OutputWatchKind.Finished or OutputWatchKind.Failed, AgentDisplayState.Failed):
                    return new("Program reported failure.", NoticeSeverity.Failure);
                case (OutputWatchKind.Waiting, AgentDisplayState.Waiting):
                    return new(status.Text + ".", NoticeSeverity.Information);
            }
        }
        if (frame is null || frame.Offset < offset) return null;
        if (frame.Offset != offset)
        {
            var resized = OnlyResized(frame, offset);
            offset = frame.Offset;
            if (!resized) lastOutput = elapsed;
            if (request.Kind == OutputWatchKind.Literal)
            {
                var before = previous;
                previous = OutputRows.Recent(frame);
                if (!resized && Appeared(before, previous, request.Literal))
                    return new("Requested text appeared.", NoticeSeverity.Information);
            }
        }
        return request.Kind == OutputWatchKind.Quiet && elapsed - lastOutput >= TimeSpan.FromSeconds(request.Seconds)
            ? new($"No new output for {request.Seconds} seconds.", NoticeSeverity.Information) : null;
    }

    internal WatchResult End(SessionEnd? end)
    {
        if (end is not { Reason: SessionEndReason.Exited, ExitCode: int code })
            return new("Watch stopped. No exit code was reported.", NoticeSeverity.Warning);
        if (code != 0 && request.Kind is OutputWatchKind.Finished or OutputWatchKind.Failed)
            return new($"Terminal exited with code {code}.", NoticeSeverity.Failure);
        return request.Kind == OutputWatchKind.Finished
            ? new("Terminal exited with code 0.", NoticeSeverity.Success)
            : new($"Watch stopped. Terminal exited with code {code} before the condition was met.", NoticeSeverity.Information);
    }

    private static bool OnlyResized(TerminalFrame frame, long previousOffset)
    {
        if (frame.Gap || frame.Changes is not { Length: > 0 } changes) return false;
        foreach (var change in changes)
            if (change.Bytes.Length != 0 || change.Columns <= 0 || change.Rows <= 0 ||
                change.Offset != ++previousOffset) return false;
        return previousOffset == frame.Offset;
    }

    private static bool Appeared(string[] before, string[] after, string literal)
    {
        if (after.Length == 0 || literal.Length == 0) return false;
        // Find the longest old suffix retained at the start of the new viewport. The prefix
        // table keeps this linear even when a progress display repeats hundreds of rows.
        Span<int> prefix = stackalloc int[after.Length];
        prefix[0] = 0;
        var shared = 0;
        for (var i = 1; i < after.Length; i++)
        {
            while (shared > 0 && after[i] != after[shared]) shared = prefix[shared - 1];
            if (after[i] == after[shared]) shared++;
            prefix[i] = shared;
        }
        shared = 0;
        foreach (var line in before)
        {
            while (shared > 0 && (shared == after.Length || line != after[shared])) shared = prefix[shared - 1];
            if (line == after[shared]) shared++;
        }
        for (var i = shared; i < after.Length; i++)
        {
            if (!after[i].Contains(literal, StringComparison.Ordinal)) continue;
            if (shared > 0 || i >= before.Length ||
                after[i].AsSpan().Count(literal.AsSpan()) > before[i].AsSpan().Count(literal.AsSpan())) return true;
        }
        return false;
    }
}
