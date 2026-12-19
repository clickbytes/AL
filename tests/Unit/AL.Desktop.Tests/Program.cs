using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Input;

Equal("safe\n    end[31m", TerminalInput.CleanPaste("safe\r\n\tend\u001b[31m\u009b\u0003"));
Equal("zażółć 界", TerminalInput.CleanPaste("zażółć 界"));
Equal("\u0003", TerminalInput.Encode(Key.C, KeyModifiers.Control, false));
Equal(null, TerminalInput.Encode(Key.C, KeyModifiers.Control | KeyModifiers.Alt, false));
Equal("\u001bOA", TerminalInput.Encode(Key.Up, KeyModifiers.None, true));
Equal("\u001b[A", TerminalInput.Encode(Key.Up, KeyModifiers.None, false));
Equal("\u001b[Z", TerminalInput.Encode(Key.Tab, KeyModifiers.Shift, false));
Equal("\r", TerminalInput.Encode(Key.Enter, KeyModifiers.None, false));

try
{
    TerminalInput.CleanPaste(new string('x', TerminalInput.PasteLimit + 1));
    throw new Exception("Oversized paste was accepted.");
}
catch (InvalidOperationException) { }

var cells = TerminalGrid.Cells("A界e\u0301", 2).ToArray();
Equal((2, 1, "A"), cells[0]);
Equal((3, 2, "界"), cells[1]);
Equal((5, 1, "e\u0301"), cells[2]);
Equal((4, 1, "x"), TerminalGrid.Cells("Ax", 2, [2, 1]).Last());

var frame = new TerminalFrame(5, 10, 4, 0, 0, true, false, false,
    [new TerminalRun(0, 0, "A界x", 0xEEEEEE, 0, CellWidths: [1, 2, 1])], ["prior"]);
Equal("ior" + Environment.NewLine + "A界x",
    TerminalGrid.Copy(frame, new CellSelection(new CellPoint(1, 3), new CellPoint(0, 2))));
Equal("A界", TerminalGrid.Copy(frame with { Alternate = true },
    new CellSelection(new CellPoint(0, 0), new CellPoint(0, 2))));
Console.WriteLine("Desktop input and grid tests passed.");

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}, received {actual}.");
}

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
Console.WriteLine("Desktop attachment epochs and terminal mode synchronization passed.");
