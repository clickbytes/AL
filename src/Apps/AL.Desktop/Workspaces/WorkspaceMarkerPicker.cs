using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class WorkspaceMarkerPicker : ComboBox
{
    private const string ClearLabel = "No marker";
    private readonly string? unknownId;

    internal WorkspaceMarkerPicker(string? selectedId)
    {
        Name = "WorkspaceMarkerPicker";
        unknownId = selectedId is not null && WorkspaceMarkerCatalog.Find(selectedId) is null ? selectedId : null;
        ItemsSource = new[] { ClearLabel }.Concat(WorkspaceMarkerCatalog.All.Select(marker =>
            $"{marker.Emoji} {marker.Label}")).Concat(unknownId is null ? [] : [$"Unknown marker ({unknownId})"]);
        var index = selectedId is null ? -1 : WorkspaceMarkerCatalog.All.ToList().FindIndex(marker => marker.Id == selectedId);
        SelectedIndex = selectedId is null ? 0 : index >= 0 ? index + 1 : WorkspaceMarkerCatalog.All.Count + 1;
        AutomationProperties.SetName(this, "Workspace marker");
        AutomationProperties.SetHelpText(this, "Choose a marker or No marker. Use arrow keys to select and Escape to cancel the dialog.");
    }

    internal string? SelectedMarkerId => SelectedIndex <= 0 ? null : SelectedIndex <= WorkspaceMarkerCatalog.All.Count
        ? WorkspaceMarkerCatalog.All[SelectedIndex - 1].Id : unknownId;
}
