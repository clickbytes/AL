namespace AL.Desktop;

/// <summary>Refresh shared layout indicators, keeping incomplete and restoring layouts out of autosave.</summary>
internal sealed class LayoutChanges(WindowPhases phases, Action labels, Action overview,
    Func<bool> canSave, Action markDirty) : ILayoutSaver
{
    public void Changed()
    {
        labels();
        if (!phases.IsClosing && !phases.IsRestoringLayout) overview();
        if (!phases.IsClosing && phases.MaySaveLayout && canSave()) markDirty();
    }
}
