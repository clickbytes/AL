namespace AL.Desktop;

internal sealed class ProjectParts
{
    internal ProjectParts(WindowContext window, Action refreshCpu, Func<IEnumerable<ProjectMembership>> members,
        Func<Exception, bool> expected, Func<Guid, Task> history, Func<Guid, Task> create)
    {
        Membership = new(window.Windows.Own, window.Redraw, refreshCpu);
        Updates = new(Membership, window.Life, window.Activity, window.Notices, members, expected);
        Folders = new(Membership, Updates, window.Dialogs, window.Life, window.Activity, window.Notices);
        Actions = new(Membership, Updates, window.Workspace, window.Life, window.Dialogs, window.Notices,
            window.Services.Assistant, window.Brushes, () => window.Settings.Current.DefaultLimits.CpuBasisPoints);
        Palette = new(Membership, window.Workspace, Actions, Folders, history, create);
    }

    internal ProjectMembership Membership { get; }
    internal ProjectUpdates Updates { get; }
    internal ProjectFolderChoices Folders { get; }
    internal ProjectActions Actions { get; }
    internal ProjectPalette Palette { get; }
}
