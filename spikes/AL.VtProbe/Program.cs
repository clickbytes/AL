using System.Text;
using AL.VtProbe;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length is not (0 or 1 or 3))
{
    Console.Error.WriteLine("Usage: AL.VtProbe [pty.json | capture.bin columns rows]");
    return 2;
}

bool ok = Check("utf8", TerminalCases.Utf8);
ok &= Check("color", TerminalCases.Color);
ok &= Check("alternate", TerminalCases.Alternate);
ok &= Check("resize", TerminalCases.Resize);
if (args.Length == 1)
    ok &= Check("recording", () => ConPtyRecording.Verify(args[0]));
if (args.Length == 3)
    ok &= Check("capture", () => Replay.Compare(args[0], int.Parse(args[1]), int.Parse(args[2])));
return ok ? 0 : 1;

static bool Check(string name, Func<bool> test)
{
    try
    {
        bool passed = test();
        Console.WriteLine($"{name} {(passed ? "PASS" : "FAIL")}");
        return passed;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"{name} FAIL {exception}");
        return false;
    }
}
