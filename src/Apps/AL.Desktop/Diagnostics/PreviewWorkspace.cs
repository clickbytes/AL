using AL.Commands;
using AL.Session.Contracts;
using AL.Workspaces;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AL.Desktop.PreviewSteps;

namespace AL.Desktop;

internal static class PreviewWorkspace
{
    internal static async Task CheckWorkspaceAsync(TerminalWindow window, Guid original, TimeSpan budget)
    {
        var link = window.Controller;
        var lead = window.ActiveController;
        SessionController Shown() => window.ActiveController;
        var leadScreen = ShownScreen(window);
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        void Press(Key key, KeyModifiers modifiers = chord)
        {
            var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
            window.Terminal.RaiseEvent(args);
            if (!args.Handled) throw new InvalidOperationException($"Unhandled key {key}");
        }
        async Task WaitAsync(Func<bool> ready, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ready))] string? step = null)
        {
            using var timeout = new CancellationTokenSource(budget);
            try { while (!ready()) await Task.Delay(20, timeout.Token); }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"Workspace timed out on {step}. {Shown().Message} " +
                    $"Current: {Shown().Current}. Notices: {string.Join(" | ", window.Notices.History.Take(4).Select(notice => notice.Text))}");
            }
        }

        Press(Key.P);
        var profilePalette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
        var profileSearch = profilePalette.GetVisualDescendants().OfType<TextBox>().Single();
        profileSearch.Text = "choose default shell";
        await Task.Delay(100);
        profileSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        ComboBox? List(string name) => window.GetVisualDescendants().OfType<ComboBox>()
            .SingleOrDefault(c => c.Name == name && c.IsEffectivelyVisible && c.IsEffectivelyEnabled);
        await WaitAsync(() => List("SettingsDefaultShell") is not null);
        var profileChoices = List("SettingsDefaultShell")!;
        var cmdIndex = Array.IndexOf(link.Shells.ToArray(), "cmd");
        if (cmdIndex < 0) throw new InvalidOperationException("CMD missing from available shells.");
        profileChoices.SelectedIndex = cmdIndex + 1;
        await WaitAsync(() => window.Notices.History.Any(notice => notice.Text.Contains("Command Prompt")));
        if (lead.Current?.Id != original)
            throw new InvalidOperationException("Changing the profile replaced the existing session.");

        Press(Key.P);
        profileSearch.Text = "choose limit group";
        await Task.Delay(100);
        profileSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        const string smallGroup = "Small (up to 16 terminals)";
        await WaitAsync(() => List("SettingsAdmissionDomain")?.Items.OfType<string>().Contains(smallGroup) == true);
        List("SettingsAdmissionDomain")!.SelectedItem = smallGroup;
        await WaitAsync(() => window.Notices.History.Any(notice => notice.Text.Contains(smallGroup)));
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "HomeReturnToTerminal")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => !window.GetVisualDescendants().OfType<WorkspaceToolHost>().Single().IsVisible);

        Press(Key.T);
        await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id != original);
        var second = Shown().Current!;
        var secondScreen = ShownScreen(window);
        if (second.Shell != "cmd")
            throw new InvalidOperationException("New tab did not use the explicitly selected profile.");
        SessionInfo? third = null;
        try
        {
            Button Tab(string screen) => Named<Button>(window, screen);
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Press(Key.T);
            await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current is { } current &&
                current.Id != original && current.Id != second.Id);
            third = Shown().Current!;
            var thirdPane = Shown();
            var thirdScreen = ShownScreen(window);
            var first = link.Sessions.Single(session => session.Id == original);
            using var domainTimeout = new CancellationTokenSource(budget);
            var thirdWriter = thirdPane.ActiveWriter ?? throw new InvalidOperationException("Third writer missing.");
            var domains = await thirdPane.ReadDomainsAsync(domainTimeout.Token);
            if (domains.RootReservedSlots != 3 || domains.Domains.Single(d => d.Id == "background").ReservedSlots != 2 ||
                domains.Domains.Single(d => d.Id == "local").ReservedSlots != 1)
                throw new InvalidOperationException("Shells were not charged to their selected domains.");

            var limited = await thirdPane.SetDomainLimitAsync(thirdWriter, "background", 2, domainTimeout.Token);
            if (limited.Domains.Single(d => d.Id == "background").SlotLimit != 2)
                throw new InvalidOperationException("Domain update did not return the configured limit.");
            try
            {
                await thirdPane.SetDomainLimitAsync(thirdWriter, "background", 1, domainTimeout.Token);
                throw new IOException("Host lowered a domain below its reservations.");
            }
            catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.DomainLimitInUse) { }
            try
            {
                await thirdPane.SetDomainLimitAsync(thirdWriter, "local", 4, domainTimeout.Token);
                throw new IOException("Writer changed the limit in another domain.");
            }
            catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.DomainMismatch) { }
            var restoredLimit = await thirdPane.SetDomainLimitAsync(thirdWriter, "background", 16, domainTimeout.Token);
            if (restoredLimit.Domains.Single(d => d.Id == "background").SlotLimit != 16)
                throw new InvalidOperationException("Domain limit was not restored.");
            Click(Tab(leadScreen));
            await WaitAsync(() => Shown() == lead && lead.CanWrite && lead.Current?.Id == original);
            var restored = lead.ActiveWriter ?? throw new InvalidOperationException("First writer missing.");
            Click(Tab(secondScreen));
            await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id == second.Id);
            Click(Tab(leadScreen));
            await WaitAsync(() => Shown() == lead && !lead.Busy && lead.CanWrite && lead.Current?.Id == original);
            // Every pane keeps its own connection, so showing another screen renews nothing.
            if (lead.ActiveWriter != restored)
                throw new InvalidOperationException("Switching screens changed the writer of a screen.");

            await lead.ResizeAsync(window.Terminal.GridSize, restored);
            await WaitAsync(() => lead.Frame is { } settled &&
                (settled.Columns, settled.Rows) == window.Terminal.GridSize);
            var frame = lead.Frame ?? throw new InvalidOperationException("Restored writer has no frame.");
            await DesktopProbe.DrawAsync(window.Terminal, f => f.Runs.Any(r => r.Text.Contains("KEY ACK CURRENT ACTIVATION")),
                () => lead.WriteAsync("key CURRENT ACTIVATION\r", restored), budget);
            if (lead.Frame is not { } latest || latest.Columns != frame.Columns || latest.Rows != frame.Rows)
                throw new InvalidOperationException("Typing resized the restored session.");

            var detachThird = Tab(thirdScreen).ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Header, "Move to background"));
            detachThird.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitAsync(() => !lead.Busy && !window.GetVisualDescendants().OfType<Button>()
                .Any(button => button.Name == thirdScreen));
            if (lead.ActiveWriter != restored || !link.Sessions.Any(s => s.Id == third.Id &&
                s.ProcessId == third.ProcessId && !s.Exited))
                throw new InvalidOperationException("Moving an inactive screen to background changed the writer or ended its shell.");

            await PreviewTakeoverProbe.CheckAsync(lead, first, restored, budget);
            Press(Key.O);
            await Task.Delay(250);
            Press(Key.P);
            var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
            if (!palette.IsVisible) throw new InvalidOperationException("Palette did not open.");
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "overview";
            await Task.Delay(100);
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            if (palette.IsVisible) throw new InvalidOperationException("Palette did not execute.");
            Press(Key.Tab);
            await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id == second.Id);
            await KeepBusyAsync(Shown(), window.Terminal, second.Id, budget);
            Press(Key.W);
            await WaitAsync(() => AlDialogHost.For(window).Title == "Close pane?");
            Click(AlDialogHost.For(window).Surface!.GetVisualDescendants().OfType<Button>().Single(b =>
                WorkspaceButtonStyle.GetCaption(b.Content) == "Move to background"));
            await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id == original);
            if (!link.Sessions.Any(s => s.Id == second.Id)) throw new InvalidOperationException("Tab killed session.");

            await window.SelectAsync(third.Id);
            if (Shown().Current?.Id == third.Id && !Shown().CanWrite)
                await Shown().TakeAsync();
            await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id == third.Id);
            var menu = OpenPaneMenu(window.Terminal);
            var endThird = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "End terminal…"));
            endThird.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            await WaitAsync(() => AlDialogHost.For(window).Title == "End terminal?");
            var dialog = AlDialogHost.For(window).Surface!;
            Click(dialog.GetVisualDescendants().OfType<Button>().Single(b => WorkspaceButtonStyle.GetCaption(b.Content) == "End terminal"));
            await WaitAsync(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id == original);
            if (link.Sessions.Any(s => s.Id == third.Id))
                throw new InvalidOperationException("Confirmed end did not close the selected session.");

        }
        finally
        {
            foreach (var extra in new[] { second, third }.OfType<SessionInfo>())
            {
                if (!link.Sessions.Any(s => s.Id == extra.Id)) continue;
                await window.SelectAsync(extra.Id);
                var pane = Shown();
                await pane.TakeAsync();
                if (pane.Current is { CanWrite: true } active && active.Id == extra.Id)
                    await pane.CloseAsync(active.Id, active.Epoch);
            }
            await window.SelectAsync(original);
        }
        await WaitAsync(() => lead.CanWrite && lead.Frame is { Alternate: true });
        await Task.Delay(300);
    }
}
