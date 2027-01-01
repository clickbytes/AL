namespace AL.Desktop;

internal sealed record RecoveryArchive(IActivePane Active, Func<Task> Keep, Func<Task> View, Func<Task> Delete);

internal sealed class SessionRecoveryCommands(CatalogWindows catalog, CatalogOpening opening, Func<IEnumerable<IOpenWindow>> all)
{
    internal async Task<string> StartSessionTerminalsAsync(Guid id)
    {
        var holder = catalog.Holder(id);
        if (holder is null)
        {
            var opened = await opening.OpenCatalogEntryAsync(id);
            holder = catalog.Find(id);
            if (holder is null) return opened;
        }
        CatalogWindows.Focus(holder);
        // A session can have several windows, and each has its own ended panes.
        var windows = all()
            .Where(window => window != holder && window.Workspace.Id == id && !window.Phases.IsClosing && window.Screens.Views.Count > 0)
            .Prepend(holder).Select(target => target.Parts.Sessions.Recovery.Screen).ToArray();
        await holder.Parts.Sessions.Recovery.Group.StartEndedTerminalsAsync(windows);
        return "";
    }

    internal async Task<string> RunRecoveryExtraAsync(Guid id, RecoveryExtra extra)
    {
        var own = catalog.Visible.Own;
        var holder = id == own.Workspace.Id ? own : catalog.Visible.All.FirstOrDefault(window => window.Workspace.Id == id);
        if (holder is null) return "Open this session to use these.";
        // The saved tool and the text to keep belong to the terminal, so the person has to see it.
        var session = holder.Parts.Sessions.Recovery;
        if (holder != own || extra == RecoveryExtra.SavedTool) CatalogWindows.Focus(holder);
        switch (extra)
        {
            case RecoveryExtra.Settings:
                await session.Editor.EditRecoverySettingsAsync();
                break;
            case RecoveryExtra.SavedTool:
                await session.Tools.ReviewSavedToolAsync();
                break;
            case RecoveryExtra.KeepText:
                if (session.Archive.Active.Controller.ActiveWriter is null || session.Archive.Active.Terminal.SearchFrame is not { Alternate: false })
                    return "Take control of the terminal whose text you want to keep.";
                await session.Archive.Keep();
                break;
            case RecoveryExtra.ViewText:
                await session.Archive.View();
                break;
            default:
                await session.Archive.Delete();
                break;
        }
        return "";
    }
}
