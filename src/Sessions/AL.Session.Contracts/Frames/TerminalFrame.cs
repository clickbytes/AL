namespace AL.Session.Contracts;

public sealed record TerminalFrame(long Offset, int Columns, int Rows, int CursorColumn, int CursorRow,
    bool CursorVisible, bool Alternate, bool Gap, TerminalRun[] Runs, string[] History, bool ApplicationCursor = false, bool BracketedPaste = false,
    TerminalChange[]? Changes = null);

public sealed record TerminalChange(long Offset, byte[] Bytes, int Columns = 0, int Rows = 0);
