using AL.Desktop;

/// <summary>How the parts of a window end, and how one window finds a terminal in another.</summary>
internal static class WindowPartsChecks
{
    internal static async Task RunAsync()
    {
        await EndsInReverseOrderAsync();
        await EndsTheRestAfterAFailureAsync();
        RefusesAPartWithoutAnEnd();
        await FindsATerminalAsync();
    }

    private static async Task EndsInReverseOrderAsync()
    {
        var ended = new List<string>();
        var owner = new PartOwner();
        owner.Own(new Part(() => ended.Add("first")));
        owner.Own(new SlowPart(() => ended.Add("second")));
        owner.Own(new Part(() => ended.Add("third")));
        await owner.DisposeAsync();
        await owner.DisposeAsync();
        Check(ended is ["third", "second", "first"], "each part ends once, the last one first");
    }

    private static async Task EndsTheRestAfterAFailureAsync()
    {
        var ended = 0;
        var owner = new PartOwner();
        owner.Own(new Part(() => ended++));
        owner.Own(new Part(() => throw new InvalidOperationException("later")));
        owner.Own(new Part(() => throw new InvalidOperationException("first")));
        try
        {
            await owner.DisposeAsync();
            throw new TimeoutException("Nothing was thrown.");
        }
        catch (InvalidOperationException failure) { Check(failure.Message == "first" && ended == 1, "the rest ends too"); }
    }

    private static void RefusesAPartWithoutAnEnd()
    {
        try { new PartOwner().Own("text"); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Window parts: a part without an end was taken.");
    }

    private static async Task FindsATerminalAsync()
    {
        await using var host = new SessionController();
        var (own, other) = (new StandInWindow(host), new StandInWindow(host));
        var session = Guid.NewGuid();
        own.Add(Guid.NewGuid());
        var place = other.Add(session);
        Check(((IOpenWindows)own).Find(session) is null, "a window that does not show is not searched");
        own.Others.Add(other);
        Check(((IOpenWindows)own).Find(session) is { } found && found.Window == other && found.Screen == place.Screen &&
            found.Pane == place.Pane, "the other window has it");
        other.Screens.RemoveView(place.Screen);
        Check(((IOpenWindows)own).Find(session) is null, "a closed screen has nothing");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Window parts: " + what);
    }

    private sealed class Part(Action end) : IDisposable
    {
        public void Dispose() => end();
    }

    private sealed class SlowPart(Action end) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            end();
        }
    }
}
