using AL.Desktop;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.VisualTree;

// The lower sections of the Sessions page and the recording of a shortcut.
internal sealed partial class TourStage
{
    internal void SavedLayouts()
    {
        var saving = Window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "Before the upgrade");
        TourCapture.Until(Window, () => saving.IsCompleted, "The layout was not saved.");
        Tool("Sessions");
        TourCapture.Until(Window, () => Window.GetVisualDescendants().OfType<ListBox>()
            .Any(list => list.Name == "SavedLayouts" && list.ItemCount > 0), $"No saved layout is listed. {saving.Result.Message}");
        Find<ListBox>(list => list.Name == "SavedLayouts").BringIntoView();
        TourCapture.Pump(Window);
    }

    internal void AfterRestart()
    {
        var opening = Window.OpenSessionRecoveryAsync();
        TourCapture.Until(Window, () => opening.IsCompleted, "The recovery section is still loading.");
        var more = Find<Expander>(expander => expander.Name == "RecoveryMore" && expander.IsEffectivelyVisible);
        more.IsExpanded = true;
        TourCapture.Pump(Window);
        more.BringIntoView();
        TourCapture.Pump(Window);
    }

    internal void RecordShortcut()
    {
        Settings("keyboard");
        Activate(Find<Button>(button => button.Name?.StartsWith("ShortcutKeys_", StringComparison.Ordinal) == true &&
            button.IsEffectivelyVisible));
        Expect(Find<KeyboardPage>(_ => true).IsRecording, "No row records keys.");
    }
}
