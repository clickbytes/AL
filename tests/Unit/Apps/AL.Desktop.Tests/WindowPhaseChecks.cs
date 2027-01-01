using AL.Desktop;
using static AL.Desktop.WindowPhase;

/// <summary>Which long operations of a window may run together, without a window.</summary>
internal static class WindowPhaseChecks
{
    private static readonly WindowPhase[] Operations =
        [OpeningScreen, Splitting, Moving, ImportingScreen, RestoringLayout, Closing];

    // Rows: the phase under way. Columns: the one that asks, in the order of Operations. x may begin, - is refused.
    private static readonly (WindowPhase Under, string May)[] Table =
    [
        (OpeningScreen,   "-xxxxx"),
        (Splitting,       "x---xx"),
        (Moving,          "x---xx"),
        (ImportingScreen, "xx--xx"),
        (RestoringLayout, "xx--xx"),
        (Closing,         "xxxxxx")
    ];

    internal static void Run()
    {
        EveryPair();
        AfterACommittedClose();
        Nested();
        FailureInsideAPermit();
        WithdrawnClose();
        ShutdownDuringARestore();
        Questions();
        Console.WriteLine("PASS every allowed and refused pair of window phases, a withdrawn close and a shutdown");
    }

    private static void EveryPair()
    {
        foreach (var next in Operations)
            Enter(new WindowPhases(), next).Dispose();
        foreach (var (under, may) in Table)
        {
            for (var i = 0; i < Operations.Length; i++)
            {
                var phases = new WindowPhases();
                using var held = Enter(phases, under);
                var allowed = phases.TryEnter(Operations[i], out var permit, out var refusal);
                Check(allowed == (may[i] == 'x') && allowed == (refusal.Length == 0) && allowed == (permit is not null),
                    $"{Operations[i]} while {under}");
                Check(phases.Current == (allowed ? Operations[i] : under), $"the phase after {Operations[i]}");
                permit?.Dispose();
                Check(phases.Current == under, $"{under} again after {Operations[i]}");
            }
        }
        var busy = new WindowPhases();
        using (Enter(busy, Splitting))
            Check(!busy.TryEnter(Moving, out _, out var change) &&
                change == "Wait for the current layout change to finish.", "a layout change says why");
        using (Enter(busy, OpeningScreen))
            Check(!busy.TryEnter(OpeningScreen, out _, out var host) &&
                host == "Wait for the current host operation to finish.", "an opening screen says why");
    }

    private static void AfterACommittedClose()
    {
        var phases = new WindowPhases();
        var close = Enter(phases, Closing);
        close.Commit();
        close.Dispose();
        Check(phases.IsClosing && phases.Current == Closing, "a committed close is final");
        foreach (var next in Operations)
        {
            var allowed = phases.TryEnter(next, out var permit, out var refusal);
            // A failed restore still marks a window that the person already closed.
            Check(allowed == (next == RestoringLayout) && (allowed || refusal == "The window is closing."),
                $"{next} after the close");
            permit?.Dispose();
        }
    }

    // A phase that may join must be allowed by every phase under way, and each leaves in its own time.
    private static void Nested()
    {
        var phases = new WindowPhases();
        var restore = Enter(phases, RestoringLayout);
        var screen = Enter(phases, OpeningScreen);
        Check(!phases.TryEnter(Moving, out _, out _) && !phases.TryEnter(OpeningScreen, out _, out _),
            "the restore refuses a move, and the opening screen a second one");
        restore.Dispose();
        Check(phases.Current == OpeningScreen && !phases.IsRestoringLayout, "the restore left first");
        var move = Enter(phases, Moving);
        screen.Dispose();
        screen.Dispose();
        Check(phases.Current == Moving && phases.IsRearranging, "the screen left first");
        move.Dispose();
        Check(phases.Current == Ready, "ready");
    }

    private static void FailureInsideAPermit()
    {
        var phases = new WindowPhases();
        try
        {
            using var split = Enter(phases, Splitting);
            throw new IOException("The terminal did not start.");
        }
        catch (IOException) { }
        Check(phases.Current == Ready && !phases.IsChangingLayout, "a failed operation returns to ready");
    }

    private static void WithdrawnClose()
    {
        var phases = new WindowPhases();
        using (Enter(phases, Closing))
        {
            Check(!phases.IsClosing && phases.Current == Closing && !phases.IsChangingLayout,
                "a question is not yet a close");
            Enter(phases, Splitting).Dispose();
        }
        Check(!phases.IsClosing && phases.Current == Ready, "the person said cancel");
        Enter(phases, Moving).Dispose();
        var second = Enter(phases, Closing);
        second.Commit();
        Check(phases.IsClosing, "asked again and closed");
        try
        {
            Enter(new WindowPhases(), Splitting).Commit();
            Check(false, "only a close is committed");
        }
        catch (InvalidOperationException error) when (error.Message == "Only a close is committed.") { }
    }

    private static void ShutdownDuringARestore()
    {
        var phases = new WindowPhases();
        using var restore = Enter(phases, RestoringLayout);
        phases.SystemShutsDown = true;
        Enter(phases, Closing).Commit();
        Check(phases.IsClosing && phases.SystemShutsDown && !phases.MaySaveLayout,
            "a window that Windows closes during its restore keeps the saved layout");
    }

    private static void Questions()
    {
        // Rearranging, restoring, receiving, changing the layout, may save, may drop gone terminals.
        foreach (var (phase, answers) in new (WindowPhase, string)[]
                 {
                     (OpeningScreen, "----xx"), (Splitting, "x--xxx"), (Moving, "x--xxx"),
                     (ImportingScreen, "--xxx-"), (RestoringLayout, "-xxx--"), (Closing, "----xx")
                 })
        {
            var phases = new WindowPhases();
            using var held = Enter(phases, phase);
            bool[] actual =
            [
                phases.IsRearranging, phases.IsRestoringLayout, phases.IsReceivingScreens, phases.IsChangingLayout,
                phases.MaySaveLayout, phases.MayDropGoneTerminals
            ];
            Check(actual.Select(answer => answer ? 'x' : '-').SequenceEqual(answers) &&
                phases.IsOpeningScreen == (phase == OpeningScreen), $"the questions while {phase}");
        }
    }

    private static PhasePermit Enter(WindowPhases phases, WindowPhase next) =>
        phases.TryEnter(next, out var permit, out var refusal) ? permit
            : throw new InvalidOperationException($"{next} was refused: {refusal}");

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Window phases: " + what);
    }
}
