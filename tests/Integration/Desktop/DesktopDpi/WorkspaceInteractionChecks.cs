using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AL.Desktop;
using System.Reflection;

internal static class WorkspaceInteractionChecks
{
    internal static void CheckPaneKeyboardFocus()
    {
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
        navigation.Tabs.AddRestoredView(screen);
        navigation.RestoredScreen = screen;
        state.Layouts.Add(screen, layout);
        var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", members)!
            .CreateDelegate<Action<Guid>>(window);
        foreach (var pane in layout.Panes)
            state.Views.Add(pane.PaneId, new WorkspacePaneView(pane, activate, TerminalTheme.Carbon));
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
        }
        finally { window.Close(); }
    }

    internal static void Run(Window window)
    {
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
        var terminalPage = Named<Button>("SettingsAppearanceTypography");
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
        PointAndClick("SettingsAppearanceThemes");
        var swatches = window.GetVisualDescendants().OfType<Button>()
            .Where(x => x.Name?.StartsWith("SettingsSwatch") == true).ToArray();
        if (swatches.Length != 8) throw new InvalidOperationException("Expected eight theme swatches.");
        foreach (var swatch in swatches)
        {
            if (swatch.BorderThickness.Left == 2) continue; // Already committed selection is not a draft edit.
            PointAndClick(swatch.Name!);
            if (swatch.BorderThickness.Left != 2)
                throw new InvalidOperationException("Theme selection missing: " + swatch.Name);
            var applySettings = Named<Button>("ApplySettings");
            if (!applySettings.IsEnabled) throw new InvalidOperationException("Theme edit was not staged: " + swatch.Name);
            PointAndClick("ApplySettings");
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
        PointAndClick("SettingsPageterminal");
        var headerMode = Named<ComboBox>("ResourceHeaderMode");
        var initialHeaderMode = headerMode.SelectedIndex;
        if (Named<CheckBox>("FooterCpu").IsEffectivelyEnabled ||
            Named<CheckBox>("FooterMemory").IsEffectivelyEnabled)
            throw new InvalidOperationException("Header mode must disable footer resource options.");
        headerMode.SelectedIndex = 0;
        PointAndClick("ApplySettings");
        foreach (var name in new[] { "FooterFolder", "FooterGit", "FooterCpu", "FooterMemory" })
        {
            var option = Named<CheckBox>(name);
            if (option.IsChecked != true) throw new InvalidOperationException("Footer default missing " + name);
            PointAndClick(name);
            if (option.IsChecked != false) throw new InvalidOperationException("Cannot hide " + name);
            if (!Named<Button>("ApplySettings").IsEnabled) throw new InvalidOperationException("Footer edit was not staged: " + name);
            PointAndClick("ApplySettings");
            PointAndClick(name);
            if (option.IsChecked != true) throw new InvalidOperationException("Cannot restore " + name);
            PointAndClick("ApplySettings");
        }
        headerMode.SelectedIndex = initialHeaderMode;
        PointAndClick("ApplySettings");
        Console.WriteLine("PASS footer field toggles by pointer");
        PointAndClick("FooterFolder");
        PointAndClick("HomeReturnToTerminal");
        if (!Named<Button>("SettingsLeaveKeepEditing").IsEffectivelyVisible)
            throw new InvalidOperationException("Leaving with a draft did not offer Keep editing.");
        PointAndClick("SettingsLeaveKeepEditing");
        if (!Named<Control>("DesktopSettings").IsEffectivelyVisible || !Named<Button>("ApplySettings").IsEnabled ||
            Named<CheckBox>("FooterFolder").IsChecked != false)
            throw new InvalidOperationException("Keep editing lost the draft or left Settings.");
        PointAndClick("HomeReturnToTerminal");
        PointAndClick("SettingsLeaveDiscard");
        if (Named<Control>("WorkspaceToolHost").IsVisible)
            throw new InvalidOperationException("Discard did not leave Settings.");
        if (!Named<Control>("WorkspaceSidebar").IsEffectivelyVisible)
            throw new InvalidOperationException("Discard did not restore the Explorer.");
        PointAndClick("ToggleInspector");
        var inspectorSummary = Named<TextBlock>("InspectorSessionSummary");
        if (!inspectorSummary.IsEffectivelyVisible || string.IsNullOrWhiteSpace(inspectorSummary.Text))
            throw new InvalidOperationException("The session summary must remain visible with no selected terminal.");
        if (Named<Slider>("InspectorCpuLimit").IsEnabled)
            throw new InvalidOperationException("No session should have no editable limit.");
        PointAndClick("ToggleInspector");
        PointAndClick("ToggleAlHome");
        PointAndClick("ToolTabLayouts");
        var history = Named<Border>("SavedLayoutsSidebar");
        window.UpdateLayout();
        var expandedWidth = history.Bounds.Width;
        if (expandedWidth < 150 || history.Bounds.Height <= 200)
            throw new InvalidOperationException("Saved layout history does not fill the page.");
        PointAndClick("ToggleLayoutHistory");
        window.UpdateLayout();
        if (history.Bounds.Width > 40 || Named<ListBox>("SavedLayouts").IsEffectivelyVisible)
            throw new InvalidOperationException("Layout history did not collapse.");
        PointAndClick("ToggleLayoutHistory");
        window.UpdateLayout();
        if (history.Bounds.Width != expandedWidth || !Named<ListBox>("SavedLayouts").IsEffectivelyVisible)
            throw new InvalidOperationException("Layout history did not reopen.");
        PointAndClick("HomeReturnToTerminal");
        var terminal = ((AL.Desktop.TerminalWindow)window).Terminal;
        terminal.Show(new AL.Session.Contracts.TerminalFrame(1, 24, 4, 0, 0, true, false, false,
            [new(0, 0, "palette test", 0xCDD8E3, 0x15191F)], ["earlier"]));
        void RunPalette(string text, bool blocked = false)
        {
            PointAndClick("OpenCommandPalette");
            var input = Named<TextBox>("PaletteInput");
            input.Text = text;
            Flush();
            if (Named<ListBox>("PaletteResults").Items.Count != 1)
                throw new InvalidOperationException("Expected one palette command for " + text);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Flush();
            if (input.IsEffectivelyVisible != blocked)
                throw new InvalidOperationException("Unexpected command availability for " + text);
            if (blocked) Escape();
        }
        RunPalette("Copy selection", blocked: true);
        RunPalette("Select all loaded text");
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
