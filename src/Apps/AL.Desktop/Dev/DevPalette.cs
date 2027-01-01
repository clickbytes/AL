namespace AL.Desktop;

internal sealed class DevPalette(DevMode mode, IWindowLife life, INotices notices,
    params Func<IEnumerable<WorkspaceCommand>>[] groups)
{
    internal IEnumerable<WorkspaceCommand> Commands()
    {
        if (life.Ending) yield break;
        if (!mode.Enabled)
        {
            // Visible only when the palette query is exactly one of the cheat codes.
            yield return new("Enable developer mode", "", () =>
            {
                if (life.Ending) return Task.CompletedTask;
                mode.Enable();
                notices.Post("Developer mode on. Search \"dev\" in the command palette.", NoticeSeverity.Information);
                return Task.CompletedTask;
            }, "", PaletteCategory.Dev, Id: "dev.enable", Secret: DevMode.Codes);
            yield break;
        }

        yield return new("Dev · Disable developer mode", "", () =>
        {
            if (life.Ending) return Task.CompletedTask;
            mode.Disable();
            notices.Post("Developer mode off.", NoticeSeverity.Information);
            return Task.CompletedTask;
        }, "developer cheat", PaletteCategory.Dev, Id: "dev.disable");
        foreach (var command in groups.SelectMany(group => group()))
        {
            // A palette can remain open while the window closes or developer mode changes.
            yield return command with
            {
                Execute = () => !life.Ending && mode.Enabled ? command.Execute() : Task.CompletedTask
            };
        }
    }
}
