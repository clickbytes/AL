namespace AL.Session.Contracts;

public sealed record TerminalRun(int Row, int Column, string Text, int Foreground, int Background, int Style = 0, int[]? CellWidths = null);

public sealed record TerminalFrame(long Offset, int Columns, int Rows, int CursorColumn, int CursorRow,
    bool CursorVisible, bool Alternate, bool Gap, TerminalRun[] Runs, string[] History, bool ApplicationCursor = false, bool BracketedPaste = false,
    TerminalChange[]? Changes = null);

public sealed record SessionInfo(Guid Id, string Shell, int ProcessId, long StartedUtcTicks,
    long Epoch, bool CanWrite, bool Exited);

public sealed record View(SessionInfo Session, TerminalFrame? Frame);

public sealed record TerminalChange(long Offset, byte[] Bytes, int Columns = 0, int Rows = 0);
