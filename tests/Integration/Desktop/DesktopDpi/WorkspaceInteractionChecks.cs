using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AL.Desktop;
using AL.Workspaces;
using System.Reflection;

internal static class WorkspaceInteractionChecks
{
    private static void SelectTerminalOutsideZoom()
    {
        using var open = new SubstituteWindow();
        var left = open.Terminals.Add(true);
        var right = open.Terminals.Add(true);
        var window = open.Window;
        open.Wait(window.Controller.RefreshListAsync());
        var (screen, first) = open.Show(left);
        var second = open.Split(screen, right);
        var a = open.View(first).Terminal;
        var b = open.View(second).Terminal;
        a.Focus();
        open.Wait(window.RunCommandAsync(WorkspaceActionIds.PaneZoom));
        if (!a.IsFocused || window.IsVisualAncestorOf(b))
            throw new InvalidOperationException("The first terminal must be focused and zoomed before selection.");

        open.Wait(window.SelectAsync(right.Id));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        if (window.Context.Panes.ActiveLayout?.ActivePaneId != second || !b.IsFocused || a.IsFocused ||
            !window.IsVisualAncestorOf(a) || !window.IsVisualAncestorOf(b))
            throw new InvalidOperationException("Selecting a terminal outside zoom must focus its pane and restore the split.");
    }

    internal static void CheckPaneKeyboardFocus()
    {
        PaneHost.InUiContext(SelectTerminalOutsideZoom);
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new TerminalWindow(diagnostic: true);
        T Field<T>(string name) => (T)typeof(TerminalWindow).GetField(name, members)!.GetValue(window)!;
        WorkspaceCommand Action(string id, string? variant = null) =>
            ((IEnumerable<WorkspaceCommand>)typeof(TerminalWindow).GetMethod("Commands", members)!
                .Invoke(window, null)!).Single(c => c.Id == id && c.Variant == variant);
        var screen = Guid.NewGuid();
        var left = new WorkspacePane(Guid.NewGuid(), null);
        var right = new WorkspacePane(Guid.NewGuid(), null);
        var state = Field<WindowPaneState>("paneState");
        var navigation = Field<WindowNavigationState>("navigation");
        if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, left, right),
                left.PaneId, out var layout)) throw new InvalidOperationException("Invalid keyboard focus fixture.");
        navigation.Tabs.Add(screen);
        navigation.SelectedScreen = screen;
        state.Layouts.Add(screen, layout);
        var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", members)!
            .CreateDelegate<Action<Guid>>(window);
        foreach (var pane in layout.Panes)
            state.Views.Add(pane.PaneId, new Pane(pane, activate, TerminalTheme.Carbon,
                window.InputScopes, ConnectedFixture.Agents));
        try
        {
            window.Show();
            // The diagnostic controller may already have published the same empty
            // inventory. Force the restored screen through the normal layout path.
            navigation.Invalidate();
            typeof(TerminalWindow).GetMethod("Refresh", members)!.Invoke(window, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var first = state.Views[left.PaneId].Terminal;
            var second = state.Views[right.PaneId].Terminal;
            void ExpectBothAttached()
            {
                var surface = Field<Border>("workspaceSurface");
                if (state.DisplayedScreen != screen || surface.Child is not ScreenLayoutView ||
                    !surface.IsVisualAncestorOf(first) || !surface.IsVisualAncestorOf(second) ||
                    !first.IsEffectivelyVisible || !second.IsEffectivelyVisible ||
                    first.Bounds.Width <= 0 || second.Bounds.Width <= 0)
                    throw new InvalidOperationException("Expected two visible terminals on the restored screen.");
            }
            ExpectBothAttached();
            QolTextSizeChecks.CheckRouted(window, left, right, state.Views[left.PaneId], state.Views[right.PaneId]);
            first.Focus();
            if (!first.IsFocused) throw new InvalidOperationException("Could not focus the initial terminal.");
            Action(WorkspaceActionIds.PaneZoom).Execute().GetAwaiter().GetResult();
            if (window.IsVisualAncestorOf(second) || !window.IsVisualAncestorOf(first))
                throw new InvalidOperationException("Zoom should project only the first terminal.");
            Action(WorkspaceActionIds.PaneFocus, "right").Execute().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            ExpectBothAttached();
            if (state.ActiveLayout?.ActivePaneId != right.PaneId || !second.IsFocused || first.IsFocused)
                throw new InvalidOperationException("Directional focus must leave zoom and transfer keyboard focus.");
            Action("pane.focus").Execute().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            ExpectBothAttached();
            if (state.ActiveLayout?.ActivePaneId != left.PaneId || !first.IsFocused || second.IsFocused)
                throw new InvalidOperationException("Direct focus must move keyboard focus.");

            var other = Guid.NewGuid();
            var top = new WorkspacePane(Guid.NewGuid(), null);
            var bottom = new WorkspacePane(Guid.NewGuid(), null);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Vertical, 60, top, bottom),
                    bottom.PaneId, out var vertical)) throw new InvalidOperationException("Invalid second screen.");
            navigation.Tabs.Add(other);
            navigation.SelectedScreen = screen;
            state.Layouts.Add(other, vertical);
            foreach (var pane in vertical.Panes)
                state.Views.Add(pane.PaneId, new Pane(pane, activate, TerminalTheme.Carbon,
                window.InputScopes, ConnectedFixture.Agents));
            Field<ScreenLayoutState>("screens").SetLayout(new WorkspaceScreenSplit(WorkspaceSplitAxis.Horizontal, 50,
                new WorkspaceScreenLeaf(screen), new WorkspaceScreenLeaf(other)));
            navigation.Invalidate();
            typeof(TerminalWindow).GetMethod("Refresh", members)!.Invoke(window, null);
            VisualConsistencyChecks.Flush(window);
            first.Focus();
            var input = new List<(Guid Pane, string Text)>();
            foreach (var (id, view) in state.Views)
                view.Terminal.Input += text => { input.Add((id, text)); return Task.CompletedTask; };
            void Press(Key key, RawInputModifiers modifiers, PhysicalKey physical, WorkspacePane expected)
            {
                // These layout-only panes have no session. A focus change resets their write flags.
                foreach (var pane in state.Views.Values) pane.Terminal.CanWrite = true;
                window.KeyPress(key, modifiers, physical, "");
                window.KeyRelease(key, modifiers, physical, "");
                VisualConsistencyChecks.Flush(window);
                if (state.ActiveLayout?.ActivePaneId != expected.PaneId || !state.Views[expected.PaneId].Terminal.IsFocused)
                    throw new InvalidOperationException($"Focus after {modifiers}+{key} did not reach the expected terminal.");
            }
            Press(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, right);
            if (Action(WorkspaceActionIds.PaneFocus, "right").UnavailableReason is not null)
                throw new InvalidOperationException("Palette cannot see the adjacent screen.");
            Action(WorkspaceActionIds.PaneZoom).Execute().GetAwaiter().GetResult();
            Press(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, top);
            if (!first.IsEffectivelyVisible || !window.IsVisualAncestorOf(first))
                throw new InvalidOperationException("Crossing a screen boundary left the previous screen zoomed.");
            Press(Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, bottom);
            Press(Key.PageDown, RawInputModifiers.Control, PhysicalKey.PageDown, left);
            Press(Key.PageUp, RawInputModifiers.Control, PhysicalKey.PageUp, bottom);
            Press(Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft, right);
            Press(Key.Left, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.ArrowLeft, right);
            Press(Key.PageUp, RawInputModifiers.Control, PhysicalKey.PageUp, left);
            Press(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, right);
            Press(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, top);
            Press(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, top);
            window.KeyTextInput("here");
            if (!input.SequenceEqual([(top.PaneId, "\t"), (top.PaneId, "here")]))
                throw new InvalidOperationException("Only plain Tab and typed text should reach the terminal on the right.");
            Console.WriteLine("PASS focus traverses four panes across visible screens, zoom, resize, wrap and final shell input");
        }
        finally { window.Close(); }
    }

    internal static void Run(Window window)
    {
        WorkspaceToolHostChecks.AllowReturn((TerminalWindow)window);
        void Flush()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
        T Named<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>()
            .SingleOrDefault(c => c.Name == name) ?? throw new InvalidOperationException("Missing " + name);
        void PointAndClick(string name)
        {
            var control = Named<Button>(name);
            control.BringIntoView();
            Flush();
            var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
            if (center is not { } point || !control.IsEffectivelyVisible || !control.IsEffectivelyEnabled ||
                !new Rect(window.ClientSize).Contains(point))
                throw new InvalidOperationException("Not reachable with pointer: " + name);
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Flush();
        }
        void Escape()
        {
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            Flush();
        }
        foreach (var width in new[] { 1099, 1100, 1101, 740 })
        {
            window.Width = width;
            Flush();
            var finder = Named<Button>("OpenCommandPalette");
            var expanded = finder.GetVisualDescendants().OfType<TextBlock>().Any(x => x.IsEffectivelyVisible);
            if (expanded != (width > 1100)) throw new InvalidOperationException($"Unexpected command finder at {width}.");
        }
        PointAndClick("ToggleSessionOverview");
        PointAndClick("OverviewSettings");
        if (!Named<Control>("DesktopSettings").IsEffectivelyVisible)
            throw new InvalidOperationException("Settings did not open.");
        if (Named<Control>("WorkspaceSidebar").IsEffectivelyVisible ||
            Named<Button>("ToggleSessionOverview").IsEffectivelyEnabled)
            throw new InvalidOperationException("Home must suppress the terminal Explorer.");
        var terminalPage = Named<Button>("SettingsPageterminal");
        if (!terminalPage.IsEffectivelyVisible) throw new InvalidOperationException("Settings page navigation is unavailable.");
        var search = Named<TextBox>("SettingsSearchQuery");
        search.Text = "terminal font";
        Flush();
        search.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
        Flush();
        if (!Named<ComboBox>("SettingsTerminalFamily").IsFocused)
            throw new InvalidOperationException("Keyboard settings search did not route and focus the terminal font field.");
        search.Text = "git branch";
        Flush();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
        Flush();
        if (!string.IsNullOrEmpty(search.Text)) throw new InvalidOperationException("Escape did not clear settings search.");
        PointAndClick("SettingsPageappearance");
        var swatches = window.GetVisualDescendants().OfType<Button>()
            .Where(x => x.Name?.StartsWith("SettingsSwatch") == true).ToArray();
        if (swatches.Length != 8) throw new InvalidOperationException("Expected eight theme swatches.");
        foreach (var swatch in swatches)
        {
            if (swatch.BorderThickness.Left == 2) continue; // Already committed selection is not a draft edit.
            PointAndClick(swatch.Name!);
            if (swatch.BorderThickness.Left != 2)
                throw new InvalidOperationException("Theme selection missing: " + swatch.Name);
            if (((AL.Desktop.TerminalWindow)window).Terminal.ColorTheme.Name != swatch.Name!["SettingsSwatch".Length..])
                throw new InvalidOperationException("The theme was not saved at once: " + swatch.Name);
            PointAndClick("OpenCommandPalette");
            if (!Named<TextBox>("PaletteInput").IsFocused) throw new InvalidOperationException("Palette did not focus.");
            if (Environment.GetEnvironmentVariable("AL_PALETTE_EVIDENCE") is { Length: > 0 } evidence)
            {
                var scale = window.RenderScaling;
                var size = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(scale * 96, scale * 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(Directory.CreateDirectory(evidence).FullName, $"{swatch.Name}-{scale * 100:0}.png"));
            }
            Escape();
            if (Named<TextBox>("PaletteInput").IsEffectivelyVisible) throw new InvalidOperationException("Escape left palette open.");
        }
        PointAndClick("SettingsSwatchCarbon");
        PointAndClick("SettingsPageterminal");
        foreach (var name in new[] { "FooterFolder", "FooterGit", "FooterCpu", "FooterMemory" })
        {
            var option = Named<CheckBox>(name);
            var shown = name is "FooterFolder" or "FooterGit";
            if (!option.IsEffectivelyEnabled || option.IsChecked != shown)
                throw new InvalidOperationException("Footer default missing " + name);
            PointAndClick(name);
            if (option.IsChecked != !shown) throw new InvalidOperationException("Cannot change " + name);
            PointAndClick(name);
            if (option.IsChecked != shown) throw new InvalidOperationException("Cannot restore " + name);
        }
        Console.WriteLine("PASS footer field toggles by pointer");
        PointAndClick("FooterFolder");
        PointAndClick("HomeReturnToTerminal");
        if (Named<Control>("WorkspaceToolHost").IsVisible || AlDialogHost.For(window).IsOpen)
            throw new InvalidOperationException("Leaving Settings asked a question.");
        if (!Named<Control>("WorkspaceSidebar").IsEffectivelyVisible)
            throw new InvalidOperationException("Leaving Settings did not restore the Explorer.");
        PointAndClick("OverviewSettings");
        PointAndClick("FooterFolder");
        PointAndClick("HomeReturnToTerminal");
        PointAndClick("ToggleInspector");
        var inspectorSummary = Named<TextBlock>("InspectorSessionSummary");
        if (!inspectorSummary.IsEffectivelyVisible || string.IsNullOrWhiteSpace(inspectorSummary.Text))
            throw new InvalidOperationException("The session summary must remain visible with no selected terminal.");
        if (Named<Slider>("InspectorCpuLimit").IsEnabled)
            throw new InvalidOperationException("No session should have no editable limit.");
        PointAndClick("ToggleInspector");
        var terminal = ConnectedFixture.ShowEmptyScreen((AL.Desktop.TerminalWindow)window).Terminal;
        Flush();
        terminal.Show(new AL.Session.Contracts.TerminalFrame(1, 24, 4, 0, 0, true, false, false,
            [new(0, 0, "palette test", 0xCDD8E3, 0x15191F)], ["earlier"]));
        void RunPalette(string text, bool blocked = false)
        {
            PointAndClick("OpenCommandPalette");
            var input = Named<TextBox>("PaletteInput");
            input.Text = text;
            Flush();
            // The query also finds other commands, and an unavailable command stands after them.
            var results = Named<ListBox>("PaletteResults");
            var rows = results.Items.OfType<ListBoxItem>().Where(item =>
                Avalonia.Automation.AutomationProperties.GetName(item)?.StartsWith(text + " · ") == true).ToArray();
            if (rows.Length != 1) throw new InvalidOperationException("Expected one palette command " + text);
            results.SelectedItem = rows[0];
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Flush();
            if (input.IsEffectivelyVisible != blocked)
                throw new InvalidOperationException("Unexpected command availability for " + text);
            if (blocked) Escape();
        }
        RunPalette("Copy selection", blocked: true);
        RunPalette("Select all text");
        if (!terminal.HasSelection) throw new InvalidOperationException("Palette did not select terminal output.");
        RunPalette("Copy selection");
        RunPalette("Find in terminal");
        if (!Named<Control>("TerminalSearch").IsEffectivelyVisible)
            throw new InvalidOperationException("Palette did not open terminal search.");
        Escape();
        terminal.Show(null);
        Console.WriteLine("PASS palette blocked copy, select loaded text, copy and find");
        Console.WriteLine("PASS headless pointer, Escape, 8 themes, inactive CPU, command finder widths 1099/1100/1101");
    }
}
