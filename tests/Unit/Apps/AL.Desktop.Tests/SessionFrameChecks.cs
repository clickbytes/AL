using AL.Desktop;

internal static class SessionFrameChecks
{
    internal static void Run()
    {
        var frame = new SessionFrame<string>("a");
        Expect(frame.Shown == "a" && frame.Members.SequenceEqual(["a"]), "a new frame shows its only window");
        Expect(frame.Show("a") is null, "showing the shown window replaces nothing");
        Expect(frame.Show("b") == "a" && frame.Show("c") == "b", "a new window replaces the shown one");
        Expect(frame.Show("a") == "c" && frame.Members.SequenceEqual(["a", "b", "c"]), "switching keeps the order of the tabs");
        Expect(frame.Remove("b") is null && frame.Shown == "a", "closing a hidden window shows nothing else");
        Expect(frame.Remove("a") == "c" && frame.Shown == "c", "closing the shown window shows the one used before it");
        Expect(frame.Remove("a") is null && frame.Shown == "c", "a window leaves once");
        Expect(frame.Remove("c") is null && frame.Shown is null && frame.Members.Count == 0, "the last window leaves an empty frame");
    }

    private static void Expect(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException($"Session frame: {what}.");
    }
}
