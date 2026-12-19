using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class WorkspaceInteractionChecks
{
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
        var swatches = window.GetVisualDescendants().OfType<Button>()
            .Where(x => x.Name?.StartsWith("SettingsSwatch") == true).ToArray();
        if (swatches.Length != 8) throw new InvalidOperationException("Expected eight theme swatches.");
        foreach (var swatch in swatches)
        {
            PointAndClick(swatch.Name!);
            if (swatch.BorderThickness.Left != 2)
                throw new InvalidOperationException("Theme selection missing: " + swatch.Name);
            PointAndClick("OpenCommandPalette");
            if (!Named<TextBox>("PaletteInput").IsFocused) throw new InvalidOperationException("Palette did not focus.");
            Escape();
            if (Named<TextBox>("PaletteInput").IsEffectivelyVisible) throw new InvalidOperationException("Escape left palette open.");
            PointAndClick("ToggleInspector");
            if (Named<Slider>("InspectorCpuLimit").IsEnabled)
                throw new InvalidOperationException("No session should have no editable limit.");
            PointAndClick("ToggleInspector");
        }
        PointAndClick("SettingsSwatchCarbon");
        foreach (var name in new[] { "FooterFolder", "FooterGit", "FooterCpu", "FooterMemory" })
        {
            var option = Named<CheckBox>(name);
            if (option.IsChecked != true) throw new InvalidOperationException("Footer default missing " + name);
            PointAndClick(name);
            if (option.IsChecked != false) throw new InvalidOperationException("Cannot hide " + name);
            PointAndClick(name);
            if (option.IsChecked != true) throw new InvalidOperationException("Cannot restore " + name);
        }
        Console.WriteLine("PASS footer field toggles by pointer");
        PointAndClick("CloseToolSettings");
        if (Named<Control>("WorkspaceToolHost").IsVisible) throw new InvalidOperationException("Settings remained open.");
        Console.WriteLine("PASS headless pointer, Escape, 8 themes, inactive CPU, command finder widths 1099/1100/1101");
    }
}
