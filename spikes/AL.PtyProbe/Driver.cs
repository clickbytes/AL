using System.Diagnostics;

namespace AL.PtyProbe;

internal record Step(long Milliseconds, string Session, string Operation, string Value, int OutputBytes);

internal sealed class Trace
{
    public DateTime Started { get; } = DateTime.UtcNow;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    public List<Step> Steps { get; } = [];

    public void Log(string session, string operation, string value, int offset)
        => Steps.Add(new(clock.ElapsedMilliseconds, session, operation, value, offset));
}

internal sealed class Driver(ConPty pty, ConsoleProcess process, string name, Trace trace)
{
    private void Record(string action, string value) =>
        trace.Log(name, action, value, pty.Output.Length);

    public void Ready(string expected)
    {
        Record("pid", process.Pid.ToString());
        pty.Output.Expect(expected, 0);
        Record("observed", expected);
    }

    public void Resize(short width, short height)
    {
        pty.Resize(width, height);
        Record("resize", $"{width}x{height}");
    }

    public void Exchange(string input, string expected)
    {
        var offset = pty.Output.Length;
        trace.Log(name, "send", input, offset);
        pty.Send(input);
        pty.Output.Expect(expected, offset);
        Record("observed", expected);
    }

    public void Exit(string command)
    {
        Record("send", command);
        pty.Send(command);
        var code = process.WaitForExit();
        Record("exit", code.ToString());
        if (code != 0) throw new InvalidOperationException($"{name} exited with {code}");
    }
}
