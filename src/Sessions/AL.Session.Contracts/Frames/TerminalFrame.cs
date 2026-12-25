namespace AL.Session.Contracts;

public sealed record TerminalFrame(long Offset, int Columns, int Rows, int CursorColumn, int CursorRow,
    bool CursorVisible, bool Alternate, bool Gap, TerminalRun[] Runs, string[] History, bool ApplicationCursor = false, bool BracketedPaste = false,
    TerminalChange[]? Changes = null,
    // The cursor that the program asked for, as DECSCUSR numbers it: 0 none, 1 and 2 block, 3 and 4 underline,
    // 5 and 6 bar. Without a shape the blink request says nothing.
    int CursorStyle = 0, bool CursorBlinking = false);

public sealed record TerminalChange(long Offset, byte[] Bytes, int Columns = 0, int Rows = 0);
