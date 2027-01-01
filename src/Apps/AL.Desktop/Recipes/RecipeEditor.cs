using AL.Workspaces;
using System.Security.Cryptography;
using System.Text.Json;

namespace AL.Desktop;

internal sealed class RecipeEditor(SessionOperation operation, ICommandRunner commands, IWindowLife life,
    IDialogs dialogs, INotices notices, AgentAccounts accounts, TerminalLaunch launch, Func<bool> canCreate,
    Func<Exception, bool> expected, RecipeCapture capture, RecipeLauncher launcher)
{
    internal Task SaveRecipeAsync() => ShowRecipeAsync(saving: true);
    internal Task StartRecipeAsync() => ShowRecipeAsync(saving: false);

    private async Task ShowRecipeAsync(bool saving)
    {
        if (operation.Opening || !commands.Available || !saving && !canCreate()) return;
        operation.Opening = true;
        try
        {
            var source = saving ? await capture.CaptureAsync() : await ChooseRecipeAsync();
            if (life.Ending || source is null) return;
            var available = await accounts.ReloadAsync() ? accounts.CommandProfiles() : [];
            if (life.Ending) return;
            var profiles = RecipeProfile.Choices(launch.OfferedShells, launch.ShellChoiceName, available, source);
            var reviewed = await new RecipeDialog(dialogs, source, profiles, saving,
                () => dialogs.PickFolderAsync("Choose a project folder")).ReviewAsync();
            if (life.Ending || reviewed is null) return;
            if (saving)
            {
                await Task.Run(() => SessionRecipeStore.Open().Save(reviewed));
                if (!life.Ending) notices.Post("Session recipe saved.", NoticeSeverity.Success);
            }
            else await launcher.LaunchAsync(reviewed.Fresh());
        }
        catch (Exception failure) when (expected(failure) ||
            failure is CryptographicException or JsonException or ArgumentException or NotSupportedException)
        {
            if (!life.Ending) notices.Post($"Could not {(saving ? "save" : "start")} the recipe. {failure.Message}", NoticeSeverity.Failure);
        }
        finally { operation.Opening = false; }
    }

    private async Task<SessionRecipe?> ChooseRecipeAsync()
    {
        var (items, unavailable) = await Task.Run(() => SessionRecipeStore.Open().List());
        if (life.Ending) return null;
        if (unavailable > 0) notices.Refuse($"Could not read {unavailable} saved session recipe(s).");
        if (items.Length > 0) return await RecipeDialog.PickAsync(dialogs, items);
        if (unavailable == 0) notices.Refuse("Save a session recipe first.");
        return null;
    }
}
