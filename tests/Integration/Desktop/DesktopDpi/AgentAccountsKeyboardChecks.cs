using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>Adding, renaming and removing an account by keyboard, and where the focus goes.</summary>
internal static class AgentAccountsKeyboardChecks
{
    internal static void CheckKeyboard(TerminalWindow window, AgentAccountsView page, string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "typed")).FullName;
        var attach = Find<Button>(page, "AgentAttach");
        attach.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var name = Find<TextBox>(page, "AgentFormName");
        if (!name.IsFocused) throw new InvalidOperationException("The form did not focus the name.");
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (name.IsEffectivelyVisible || !attach.IsFocused || !page.IsEffectivelyVisible)
            throw new InvalidOperationException("Escape must close the form and return the focus.");

        Press(window, Key.Enter, PhysicalKey.Enter);
        Type(window, "Typed");
        Press(window, Key.Tab, PhysicalKey.Tab);
        if (!Find<ComboBox>(page, "AgentFormAgent").IsKeyboardFocusWithin)
            throw new InvalidOperationException("Tab did not reach the agent choice.");
        Press(window, Key.Tab, PhysicalKey.Tab);
        var input = Find<TextBox>(page, "AgentFormFolder");
        if (!input.IsFocused) throw new InvalidOperationException("Tab did not reach the folder.");
        Type(window, folder + "-absent");
        Press(window, Key.Enter, PhysicalKey.Enter);
        var error = Find<TextBlock>(page, "AgentFormError");
        Wait(window, () => error.IsEffectivelyVisible, "A failed attach showed no reason.");
        if (name.Text != "Typed" || input.Text != folder + "-absent" || Rows(page).Length != 2)
            throw new InvalidOperationException("A failed attach lost the input.");
        input.Focus();
        input.Text = folder;
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == 3 && Focused(window)?.Name?.StartsWith("AgentMain_") == true,
            "Attach by keyboard did not add the account and focus it.");
        var added = Rows(page)[2];
        var id = added.Row.Profile.Id.ToString("N");
        ExpectNames(page);

        ChooseByKeyboard(window, added, "AgentMenuRename");
        var editor = Find<TextBox>(added, "AgentRenameInput_" + id);
        Wait(window, () => editor.IsFocused, "Rename did not focus the name.");
        ExpectNames(page);
        Type(window, "Renamed");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => added.Row.Profile.Name == "Renamed" && !added.IsRenaming &&
            Focused(window)?.Name == "AgentMain_" + id, "Rename by keyboard failed or lost the focus.");

        var middle = Rows(page)[1];
        var more = Part<Button>(middle, "AgentMore_");
        if (Part<Button>(middle, "AgentMain_").IsVisible)
            throw new InvalidOperationException("A missing folder has no main button.");
        var host = AlDialogHost.For(window);
        ChooseByKeyboard(window, middle, "AgentMenuRemove");
        Wait(window, () => host.IsOpen, "Removing did not ask.");
        var asked = Texts(host.Surface!);
        if (!asked.Contains("Remove account?") ||
            !asked.Contains($"AL forgets Missing. The folder {middle.Row.Folder} and its sign-in stay on disk.") ||
            asked.Any(text => text.Contains("Detach", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The confirmation is wrong: " + string.Join(" | ", asked));
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (host.IsOpen || Rows(page).Length != 3 || !more.IsFocused)
            throw new InvalidOperationException("Cancelling the confirmation must keep the account.");
        ChooseByKeyboard(window, middle, "AgentMenuRemove");
        Wait(window, () => host.IsOpen, "Removing did not ask.");
        var accept = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => !button.IsCancel);
        if (WorkspaceButtonStyle.GetCaption(accept.Content) != "Remove account")
            throw new InvalidOperationException("The confirm button does not say Remove account.");
        accept.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == 2 && Focused(window)?.Name == "AgentMain_" + id,
            "Removing must move the focus to the next account.");

        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        settings.NavigateTo(new("appearance"));
        Flush(window);
        var search = Find<TextBox>(settings, "SettingsSearchQuery");
        search.Text = "claude";
        search.Focus();
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Focused(window)?.Name == "AgentFoundAdd", "Settings search did not reach the accounts page.");

        var chosen = Directory.CreateDirectory(Path.Combine(root, "picked")).FullName;
        var real = page.Dialogs;
        page.Dialogs = real with { PickFolder = _ => Task.FromResult<string?>(chosen) };
        Click(window, Find<Button>(page, "AgentNew"));
        Click(window, Find<Button>(page, "AgentFormBrowse"));
        Find<TextBox>(page, "AgentFormName").Text = "Fresh";
        ExpectNames(page);
        // No turn of the dispatcher comes between the two, so the account is always added after the focus has moved.
        Find<Button>(page, "AgentFormSubmit").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        var elsewhere = Part<Button>(added, "AgentMore_");
        elsewhere.Focus(NavigationMethod.Tab);
        Wait(window, () => Rows(page).Length == 3 && Directory.Exists(Path.Combine(chosen, "Fresh")) &&
            attach.IsEffectivelyEnabled, "The new account folder was not created in the picked folder.");
        Flush(window);
        if (!elsewhere.IsFocused)
            throw new InvalidOperationException("An added account took the focus from another control." + FocusChanges.Describe(window));
        page.Dialogs = real;
    }
}
