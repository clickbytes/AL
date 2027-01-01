using AL.Desktop;
using AL.Session.Contracts;
using static Same;

internal static class AttachmentStateChecks
{
    internal static void Run()
    {
        var frame = TerminalGridChecks.Frame();
        // Apply replies from two lanes in an order that would otherwise re-enable stale input.
        var attachment = new AttachmentState();
        var first = new SessionInfo(Guid.NewGuid(), "cmd", 100, 1, 1, true, false);
        attachment.Reset(first);
        Equal(false, attachment.Ready);
        Equal(true, attachment.Apply(new(first, frame)));
        Equal(true, attachment.Ready);
        attachment.Size = (80, 24);
        var observer = first with { Epoch = 2, CanWrite = false };
        Equal(true, attachment.Apply(new(observer, null)));
        Equal(false, attachment.Ready);
        Equal(-1L, attachment.Offset);
        Equal(null, attachment.Size);
        Equal(false, attachment.Apply(new(first, frame)));
        var next = first with { Epoch = 3 };
        Equal(true, attachment.Apply(new(next, null)));
        Equal(false, attachment.Ready);
        Equal(true, attachment.Apply(new(next, frame with { Offset = 7, BracketedPaste = true })));
        Equal(true, attachment.Ready);
        Equal(false, attachment.Apply(new(next, frame)));
        Equal(true, attachment.Frame!.BracketedPaste);
        attachment.Reset(first with { Id = Guid.NewGuid() });
        Equal(false, attachment.Apply(new(next, frame)));
        Equal(false, attachment.Ready);
    }
}
