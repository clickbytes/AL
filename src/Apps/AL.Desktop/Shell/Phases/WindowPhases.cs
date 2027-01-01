using System.Diagnostics.CodeAnalysis;

namespace AL.Desktop;

/// <summary>The long operations of a window, during which its screens and panes are not what they were.</summary>
internal enum WindowPhase { Ready, OpeningScreen, Splitting, Moving, ImportingScreen, RestoringLayout, Closing }

/// <summary>The right to be in a phase. Disposing it returns the window to what it did before.</summary>
internal sealed class PhasePermit(WindowPhases phases, WindowPhase phase) : IDisposable
{
    internal WindowPhase Phase => phase;

    /// <summary>The close goes ahead and cannot be withdrawn any more.</summary>
    internal void Commit() => phases.Commit(this);

    public void Dispose() => phases.Leave(this);
}

/// <summary>What one window is doing, whether another operation may join it, and what may happen meanwhile.</summary>
internal sealed class WindowPhases
{
    // What may begin while a phase is under way. Everything else is refused.
    private static readonly Dictionary<WindowPhase, WindowPhase[]> MayBegin = new()
    {
        // A person can split, move or reopen while a screen opens, and open one during every other change.
        [WindowPhase.OpeningScreen] = [WindowPhase.Splitting, WindowPhase.Moving, WindowPhase.ImportingScreen,
            WindowPhase.RestoringLayout, WindowPhase.Closing],
        [WindowPhase.Splitting] = [WindowPhase.OpeningScreen, WindowPhase.RestoringLayout, WindowPhase.Closing],
        [WindowPhase.Moving] = [WindowPhase.OpeningScreen, WindowPhase.RestoringLayout, WindowPhase.Closing],
        // A read-only copy or a screen beside may be shown while screens still arrive.
        [WindowPhase.ImportingScreen] = [WindowPhase.OpeningScreen, WindowPhase.Splitting,
            WindowPhase.RestoringLayout, WindowPhase.Closing],
        [WindowPhase.RestoringLayout] = [WindowPhase.OpeningScreen, WindowPhase.Splitting,
            WindowPhase.RestoringLayout, WindowPhase.Closing],
        // While the person is still asked, the window works as before.
        [WindowPhase.Closing] = [WindowPhase.OpeningScreen, WindowPhase.Splitting, WindowPhase.Moving,
            WindowPhase.ImportingScreen, WindowPhase.RestoringLayout, WindowPhase.Closing]
    };

    // Once the close is committed, only the mark of a failed restore, which keeps the window from saving.
    private static readonly WindowPhase[] AfterTheClose = [WindowPhase.RestoringLayout];

    private readonly List<PhasePermit> permits = [];

    /// <summary>The newest phase, or Closing for good once the close is committed.</summary>
    internal WindowPhase Current => IsClosing ? WindowPhase.Closing
        : permits is [.., var newest] ? newest.Phase : WindowPhase.Ready;

    internal bool IsClosing { get; private set; }

    /// <summary>The close that was asked for last comes from Windows, which gives little time.</summary>
    internal bool SystemShutsDown { get; set; }

    internal bool IsOpeningScreen => Has(WindowPhase.OpeningScreen);

    /// <summary>Panes or screens of this window are being split or moved.</summary>
    internal bool IsRearranging => Has(WindowPhase.Splitting) || Has(WindowPhase.Moving);

    internal bool IsRestoringLayout => Has(WindowPhase.RestoringLayout);

    /// <summary>Screens from a saved layout or another window are not all in place yet.</summary>
    internal bool IsReceivingScreens => Has(WindowPhase.ImportingScreen) || IsRestoringLayout;

    /// <summary>Panes and screens are moving, so nothing else may take them apart.</summary>
    internal bool IsChangingLayout => IsRearranging || IsReceivingScreens;

    /// <summary>A window that is still restoring never replaces the layout it came from.</summary>
    internal bool MaySaveLayout => !IsRestoringLayout;

    /// <summary>A screen that is still arriving has not bound its terminals, so the list of the host cannot tell
    /// which ones are gone.</summary>
    internal bool MayDropGoneTerminals => !IsReceivingScreens;

    internal bool TryEnter(WindowPhase next, [NotNullWhen(true)] out PhasePermit? permit, out string refusal)
    {
        var under = IsClosing && !AfterTheClose.Contains(next) ? WindowPhase.Closing
            : permits.Find(held => !MayBegin[held.Phase].Contains(next))?.Phase;
        if (under is { } other)
        {
            permit = null;
            refusal = other switch
            {
                WindowPhase.Closing => "The window is closing.",
                WindowPhase.OpeningScreen => "Wait for the current host operation to finish.",
                _ => "Wait for the current layout change to finish."
            };
            return false;
        }
        permits.Add(permit = new PhasePermit(this, next));
        refusal = "";
        return true;
    }

    /// <summary>The permit, or null after <paramref name="refused"/> was told why.</summary>
    internal PhasePermit? Enter(WindowPhase next, Action<string> refused)
    {
        if (TryEnter(next, out var permit, out var refusal)) return permit;
        refused(refusal);
        return null;
    }

    internal void Commit(PhasePermit permit)
    {
        if (permit.Phase != WindowPhase.Closing) throw new InvalidOperationException("Only a close is committed.");
        if (permits.Remove(permit)) IsClosing = true;
    }

    internal void Leave(PhasePermit permit) => permits.Remove(permit);

    private bool Has(WindowPhase phase) => permits.Exists(permit => permit.Phase == phase);
}
