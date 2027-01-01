using System.Reflection;
using AL.Agents;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>A second window with the accounts page over the same file, watching one Codex account.</summary>
internal sealed class AgentAccountsOtherWindow : IDisposable
{
    private readonly TerminalWindow window = new(true) { Width = 900, Height = 900 };
    private readonly AgentAccountsView page;
    private readonly Guid watched;

    internal AgentAccountsOtherWindow(Guid watched)
    {
        this.watched = watched;
        window.Show();
        Flush(window);
        var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        open.GetAwaiter().GetResult();
        Flush(window);
        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        settings.NavigateTo(new("agents"));
        page = settings.AgentAccounts;
        Wait(window, () => Rows(page).Length == 7, "The second window did not list the accounts.");
    }

    internal bool ChecksIdle
    {
        get
        {
            Flush(window);
            return page.ChecksIdle;
        }
    }

    private AgentAccountRowView Row => Rows(page).Single(row => row.Row.Profile.Id == watched);

    internal void ExpectState(string state) =>
        Wait(window, () => State(Row) == state, $"The second window does not show {state}: {State(Row)}");

    // Follows without a reload.
    internal void ExpectDefault(Guid id) => Wait(window,
        () => Rows(page).First(row => row.Row.AgentName == "Codex").Row.Profile.Id == id &&
            Part<TextBlock>(Rows(page).Single(row => row.Row.Profile.Id == id), "AgentDescription_").Text ==
                "Codex · Default for Codex", "The second window keeps the old order.");

    // The focused row changes its place under the keyboard.
    internal void ExpectFocusKept(Guid moved)
    {
        var more = Part<Button>(Rows(page).Single(row => row.Row.Profile.Id == moved), "AgentMore_");
        more.Focus(NavigationMethod.Tab);
        var store = new AgentProfileStore(AgentProfileLocation.Resolve());
        store.Move(store.Find(moved)!, int.MinValue);
        _ = window.Context.Services.Accounts.ReloadAsync();
        ExpectDefault(moved);
        Flush(window);
        if (!more.IsFocused) throw new InvalidOperationException("The second window lost the focus." + FocusChanges.Describe(window));
    }

    // A name typed here must not overwrite one that another window saved while the editor was open.
    internal void ExpectRenameRefused()
    {
        var row = Row;
        var original = row.Row.Profile.Name;
        Choose(window, row, "AgentMenuRename");
        var editor = Part<TextBox>(row, "AgentRenameInput_");
        Wait(window, () => editor.IsVisible, "The name editor did not open.");
        var store = new AgentProfileStore(AgentProfileLocation.Resolve());
        store.Rename(store.Find(watched)!, "Named elsewhere");
        _ = window.Context.Services.Accounts.ReloadAsync();
        Wait(window, () => row.Row.Profile.Name == "Named elsewhere", "The row did not follow the new name.");
        editor.Text = "Named here";
        Click(window, Part<Button>(row, "AgentRenameSave_"));
        var error = Part<TextBlock>(row, "AgentRowError_");
        Wait(window, () => error.IsVisible, "Save overwrote the name of the other window without a word.");
        if (!error.Text!.Contains("changed in another window", StringComparison.Ordinal) ||
            store.Find(watched)!.Name != "Named elsewhere")
            throw new InvalidOperationException("The other name was not kept: " + store.Find(watched)!.Name);
        Click(window, Part<Button>(row, "AgentRenameCancel_"));
        store.Rename(store.Find(watched)!, original);
        _ = window.Context.Services.Accounts.ReloadAsync();
        Wait(window, () => row.Row.Profile.Name == original, "The name was not restored.");
    }

    public void Dispose()
    {
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }
}
