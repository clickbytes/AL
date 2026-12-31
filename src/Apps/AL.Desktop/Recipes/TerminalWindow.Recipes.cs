using AL.Workspaces;
using System.Security.Cryptography;
using System.Text.Json;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Task SaveRecipeAsync() => ShowRecipeAsync(saving: true);
    private Task StartRecipeAsync() => ShowRecipeAsync(saving: false);

    private async Task ShowRecipeAsync(bool saving)
    {
        if (openingWorkspace || !CommandsAvailable || !saving && !CanCreateWorkspace) return;
        openingWorkspace = true;
        try
        {
            var source = saving ? await CaptureRecipeAsync() : await ChooseRecipeAsync();
            if (closing || source is null) return;
            var accounts = await AgentAccounts.Shared.ReloadAsync() ? AgentAccounts.Shared.CommandProfiles() : [];
            if (closing) return;
            var profiles = RecipeProfile.Choices(OfferedShells, ShellChoiceName, accounts, source);
            var reviewed = await new RecipeDialog(this, source, profiles, saving,
                () => CliDialogs.PickFolderAsync("Choose a project folder")).ReviewAsync();
            if (closing || reviewed is null) return;
            if (saving)
            {
                await Task.Run(() => SessionRecipeStore.Open().Save(reviewed));
                if (!closing) Notify("Session recipe saved.", NoticeSeverity.Success);
            }
            else await LaunchRecipeAsync(reviewed.Fresh());
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is CryptographicException or JsonException or ArgumentException or NotSupportedException)
        {
            if (!closing) Notify($"Could not {(saving ? "save" : "start")} the recipe. {failure.Message}", NoticeSeverity.Failure);
        }
        finally { openingWorkspace = false; }
    }

    private async Task<SessionRecipe?> ChooseRecipeAsync()
    {
        var (items, unavailable) = await Task.Run(() => SessionRecipeStore.Open().List());
        if (closing) return null;
        if (unavailable > 0) Refuse($"Could not read {unavailable} saved session recipe(s).");
        if (items.Length > 0) return await RecipeDialog.PickAsync(this, items);
        if (unavailable == 0) Refuse("Save a session recipe first.");
        return null;
    }

    private async Task<SessionRecipe?> CaptureRecipeAsync()
    {
        if (Workspace.IsChangingLayout(this) ||
            Workspace.Capture(this, WorkspaceSnapshotKind.Automatic, null) is not { } snapshot ||
            snapshot.Windows.All(window => window.Tabs.Length == 0))
        {
            Refuse("Open a screen and finish arranging the session first.");
            return null;
        }
        var active = (ActivePane?.Footer ?? primaryFooter).LastFolder;
        var folders = new Dictionary<Guid, string>();
        var members = Workspace.OpenWindows.OfType<TerminalWindow>().ToArray();
        var leaves = snapshot.Windows.SelectMany(w => w.Tabs).SelectMany(t => t.Root.EnumeratePanes()).ToArray();
        foreach (var pane in leaves)
        foreach (var window in members)
        {
            var folder = window.panes.TryGetValue(pane.Id, out var view) ? view.Footer.LastFolder :
                pane.Session is { } link && window.controller.Generation == link.OwnerGeneration &&
                window.controller.Current?.Id == link.SessionId ? window.primaryFooter.LastFolder : null;
            if (string.IsNullOrWhiteSpace(folder)) continue;
            folders[pane.Id] = folder;
            break;
        }
        foreach (var pane in leaves.Where(p => p.Session is not null && !folders.ContainsKey(p.Id)))
        {
            var saved = await TerminalFolders.ResolveAsync(pane.Session, "");
            if (saved.Length > 0) folders[pane.Id] = saved;
        }
        var project = await ProjectFolders.ProposedForAsync(Workspace.Id) ??
            (string.IsNullOrWhiteSpace(active) ? LocalFiles.Home : active);
        var limits = await ReadWorkspaceCpuPolicyAsync(Workspace.Id);
        return SessionRecipe.Capture(snapshot, project, limits, folders);
    }
}
