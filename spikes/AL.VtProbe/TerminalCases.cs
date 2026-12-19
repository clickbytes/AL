using XTerm.Common;

namespace AL.VtProbe;

internal static class TerminalCases
{
    public static bool Utf8()
    {
        using var whole = Replay.Open(20, 5, "Ażółć"u8, false);
        using var split = Replay.Open(20, 5, "Ażółć"u8, true);
        foreach (var terminal in new[] { whole, split })
        {
            string text = terminal.GetLine(0).TrimEnd();
            Console.WriteLine($"text={text} cursor={terminal.Buffer.X},{terminal.Buffer.Y}");
            if (text != "Ażółć" || terminal.Buffer.X != 5 || terminal.Buffer.Y != 0)
                return false;
        }
        return true;
    }

    public static bool Color()
    {
        using var terminal = Replay.Open(20, 5, "\e[31mR\e[0mN"u8, true);
        var line = terminal.Row(0);
        var red = line[0].Attributes;
        var normal = line[1].Attributes;
        Console.WriteLine($"text={line[0].Content}{line[1].Content} fg={red.GetFgColorKind()}:{red.GetFgColor()},{normal.GetFgColorKind()}");
        return line[0].Content == "R" && line[1].Content == "N"
            && red.GetFgColorKind() == ColorMode.Palette16 && red.GetFgColor() == 1
            && normal.GetFgColorKind() == ColorMode.Default;
    }

    public static bool Alternate()
    {
        using var terminal = Replay.Open(20, 5, "MAIN\e[?1049h\e[HALT"u8, true);
        string alternate = terminal.GetLine(0).TrimEnd();
        bool switched = terminal.IsAlternateBufferActive;
        terminal.Write("\e[?1049l"u8);
        string main = terminal.GetLine(0).TrimEnd();
        Console.WriteLine($"alt={switched}:{alternate} restored={!terminal.IsAlternateBufferActive}:{main}");
        return switched && alternate == "ALT" && !terminal.IsAlternateBufferActive && main == "MAIN";
    }

    public static bool Resize()
    {
        using var terminal = Replay.Open(20, 5, "A"u8, false);
        terminal.Resize(30, 8);
        terminal.Write("\e[8;30HZ"u8);
        string start = terminal.Row(0)[0].Content;
        string end = terminal.Row(7)[29].Content;
        Console.WriteLine($"size={terminal.Cols}x{terminal.Rows} corners={start},{end}");
        return terminal.Cols == 30 && terminal.Rows == 8 && start == "A" && end == "Z";
    }
}
