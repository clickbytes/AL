namespace AL.Desktop;

/// <summary>Attaches the history page to its run actions and refreshes it while visible.</summary>
internal sealed class AgentHistoryPanel(IWindowLife life, WorkspaceToolHost pages, AgentStates states,
    AgentHistoryRuns runs) : IDisposable
{
    internal const string Name = "Agent history";
    internal AgentHistoryView View { get; private set; } = null!;

    internal AgentHistoryView Bind(AgentHistoryView view, AgentHistoryResume resume, Func<Guid?, Task> select,
        Func<Guid, Task> changeFolder, NoticeLog notices)
    {
        View = view;
        view.Load = runs.LoadAsync;
        view.Resume = resume.RunAsync;
        view.GoTo = session => runs.GoToAsync(session, select);
        view.Delete = runs.DeleteAsync;
        view.ChangeFolder = async project =>
        {
            var changed = await notices.PostedByAsync(() => changeFolder(project));
            await view.RefreshAsync();
            return changed?.Text ?? "";
        };
        states.Changed += RefreshStates;
        return view;
    }

    internal void RefreshStates()
    {
        if (!life.Ending && pages.Current == Name) View.StatesChanged();
    }

    internal async Task OpenAsync(Guid? project)
    {
        if (life.Ending) return;
        View.SetProject(project);
        var shown = pages.Current == Name;
        // Entering the page reads the history. An already open page needs an explicit refresh.
        if (await pages.OpenAsync(Name) && shown) await View.RefreshAsync();
    }

    public void Dispose() => states.Changed -= RefreshStates;
}
