using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record ShellStart(string Shell, string? Folder = null, string? Domain = null, Guid? Account = null);

/// <summary>The one way to start a shell of the shared list, including the user's own executable.</summary>
internal sealed class ShellStarter(CustomShellStart? custom)
{
    internal static ShellStarter BuiltInOnly { get; } = new(null);

    /// <summary>Null when nothing was started. The controller then carries the reason.</summary>
    internal async Task<SessionInfo?> StartAsync(SessionController controller, ShellStart start,
        (int Columns, int Rows) grid, bool keepTabs = false, Func<bool>? stillWanted = null)
    {
        var folder = start.Folder is { Length: > 0 } chosen ? chosen : null;
        // A shell that needs an account never starts without it.
        if (start.Account is not null && ShellSelection.AccountRefusal(start.Shell) is { } refusal)
        {
            controller.SetMessage(refusal);
            return null;
        }
        if (start.Shell != KnownShells.Custom)
        {
            if (stillWanted?.Invoke() == false) return null;
            if (start.Account is { } account)
                return await controller.CreateAgentShellAsync(account, start.Shell, folder, grid, start.Domain);
            if (folder is not null) return await controller.CreateInFolderAsync(start.Shell, grid, folder, start.Domain);
            if (start.Domain is { } domain) return await controller.CreateInDomainAsync(start.Shell, grid, domain);
            return await controller.CreateAsync(start.Shell, grid, keepTabs);
        }
        if (custom is null)
        {
            controller.SetMessage("The custom shell cannot be started here.");
            return null;
        }
        if (!controller.SupportsCustomShell)
        {
            controller.SetMessage("The running host does not support a custom shell. Choose another shell.");
            return null;
        }
        if (await custom.ApproveAsync(folder, controller.SetMessage) is not { } launch ||
            stillWanted?.Invoke() == false) return null;
        return await controller.CreateCliAsync(launch.Approval, launch.Arguments, launch.Folder, grid, start.Domain);
    }
}
