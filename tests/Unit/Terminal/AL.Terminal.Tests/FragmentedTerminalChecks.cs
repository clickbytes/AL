using AL.Terminal;
using static TerminalHelpers;

internal static class FragmentedTerminalChecks
{
    internal static void Run()
    {
        using var screen = new TerminalScreen(30, 5);
        using var client = new TerminalScreen(30, 5);
        var fixture = "HISTORY\r\n\r\n\r\n\r\n\r\n\e[38;2;17;34;51mż界\e[0m\e[?1h\e[?2004h"u8;
        foreach (byte value in fixture)
        {
            screen.Feed([value]);
            client.Feed([value]);
        }
        var main = screen.Snapshot(-1);
        Check(main is { ApplicationCursor: true, BracketedPaste: true, Alternate: false } &&
            main.History.Contains("HISTORY") &&
            main.Runs.Any(run => run is { Text: "ż", Foreground: 0x112233 }) &&
            main.Runs.Any(run => run is { Text: "界", Foreground: 0x112233, CellWidths: [2] }),
            "fragmented UTF-8/VT and main history");
        foreach (byte value in "\e[?1049h\e[H\e[?25lALTERNATE"u8)
            screen.Feed([value]);
        screen.Resize(32, 6);
        var alt = screen.Snapshot(main.Offset);
        Check(alt is { Alternate: true, CursorVisible: false, Gap: false } &&
            Contains(alt, "ALTERNATE") && alt.History.SequenceEqual(main.History), "alternate buffer preserves history");
        Check(alt.Changes is { Length: > 1 }, "retained VT and resize changes");
        foreach (var change in alt.Changes!)
        {
            if (change.Bytes.Length != 0)
                client.Feed(change.Bytes);
            else
                client.Resize(change.Columns, change.Rows);
            Check(client.Offset == change.Offset, "continuous change offsets");
        }
        var replay = client.Snapshot(-1);
        Check(replay.Offset == alt.Offset && replay.Columns == alt.Columns && replay.Rows == alt.Rows &&
            replay.Alternate == alt.Alternate && replay.CursorVisible == alt.CursorVisible &&
            replay.CursorColumn == alt.CursorColumn && replay.CursorRow == alt.CursorRow &&
            Lines(replay).SequenceEqual(Lines(alt)) && replay.History.SequenceEqual(alt.History), "short reconnect replay");
        foreach (byte value in "\e[?1049l\e[?25h"u8)
            screen.Feed([value]);
        var restored = screen.Snapshot(alt.Offset);
        Check(restored is { Alternate: false, CursorVisible: true } &&
            Contains(restored, "ż界"), "restored main grid");
        screen.Feed("BATCH"u8);
        Check(screen.Snapshot(screen.Offset - 1) is { Gap: true, Changes: [] }, "non-boundary offset");
        for (int i = 0; i <= TerminalScreen.ChangeLimit; i++)
            screen.Feed([0]);
        Check(screen.Snapshot(main.Offset) is { Gap: true, Changes: [] } &&
            screen.Snapshot(screen.Offset - TerminalScreen.ChangeLimit) is
                { Gap: false, Changes.Length: TerminalScreen.ChangeLimit }, "entry limit");
        Console.WriteLine("PASS fragmented VT, UTF-8, RGB, wide cells, modes, history, short replay and change-entry limit");
    }
}
