using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Skia;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AL.Session.Contracts;

Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("D"));
const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
var desktop = Assembly.Load("AL.Desktop");
var appType = desktop.GetType("AL.Desktop.DesktopApp")!;
AppBuilder.Configure(() => (Application)Activator.CreateInstance(appType, true)!)
    .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
ScreenResizeChecks.Run(desktop);
var windowType = desktop.GetType("AL.Desktop.TerminalWindow")!;
var window = (Window)Activator.CreateInstance(windowType, Members, null, [true], null)!;
window.Width = 740;
window.Height = 440;
window.Show();
Dispatcher.UIThread.RunJobs();
static void SetScaling(Window target, double scale)
{
    const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    var impl = target.PlatformImpl!;
    impl.GetType().GetField("<RenderScaling>k__BackingField", members)!.SetValue(impl, scale);
    ((Action<double>?)impl.GetType().GetProperty("ScalingChanged", members)!.GetValue(impl))?.Invoke(scale);
    Dispatcher.UIThread.RunJobs();
}
BudgetNavigationChecks.Run(window, SetScaling);
var controller = windowType.GetField("controller", Members)!.GetValue(window)!;
SessionInfo[] sessions =
[
    new(Guid.NewGuid(), "powershell", 10001, 1, 1, true, false),
    new(Guid.NewGuid(), "pwsh", 10002, 1, 1, true, false),
    new(Guid.NewGuid(), "cmd", 10003, 1, 1, true, false)
];
controller.GetType().GetProperty("Sessions", Members)!.SetValue(controller, sessions);
var screenRow = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ScreenRow");
if (screenRow.IsVisible) throw new InvalidOperationException("Empty window allocated a screen row.");
foreach (var session in sessions)
{
    windowType.GetMethod("RefreshWorkspace", Members)!.Invoke(window, [session]);
    if (screenRow.IsVisible != (session != sessions[0]))
        throw new InvalidOperationException("Screen row must expand only for multiple screens.");
}
Dispatcher.UIThread.RunJobs();

foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
{
    SetScaling(window, scale);
    Button NamedButton(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
    var title = NamedButton("ChooseTerminalTheme");
    var overview = NamedButton("ToggleSessionOverview");
    var commands = NamedButton("OpenCommandPalette");
    var full = NamedButton("ToggleFullScreen");
    var add = NamedButton("NewTerminalTab");
    var chrome = window.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "WorkspaceChrome");
    if (Math.Abs(chrome.Bounds.Height - 34) > 1)
        throw new InvalidOperationException($"Unexpected chrome height: {chrome.Bounds.Height}.");
    var tabs = window.GetVisualDescendants().OfType<ScrollViewer>()
        .Single(s => s.Name == "ScreenNavigation");
    var top = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "SessionNavigation");
    if (Math.Abs(screenRow.Bounds.Height - 26) > 1 || top.Bounds.Width <= 0 ||
        screenRow.TranslatePoint(default, window)!.Value.Y < chrome.Bounds.Height - 1 ||
        top.GetVisualDescendants().OfType<Button>().Count() != 1)
        throw new InvalidOperationException("Expected one session above three screens.");
    var pixelSize = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
    using var bitmap = new RenderTargetBitmap(pixelSize, new Vector(scale * 96, scale * 96));
    bitmap.Render(window);
    Console.WriteLine($"scale={window.RenderScaling} client={window.ClientSize} pixels={bitmap.PixelSize} tabs={tabs.Extent}/{tabs.Viewport} offset={tabs.Offset.X:0.0}");
    foreach (var button in new[] { add, overview, title, commands, NamedButton("ToggleInspector"), full })
    {
        var pos = button.TranslatePoint(default, window)!.Value;
        if (pos.X < 0 || pos.X + button.Bounds.Width > window.ClientSize.Width || button.Bounds.Width <= 0)
            throw new InvalidOperationException($"Clipped {button.Name}: {pos} {button.Bounds}");
        Console.WriteLine($"  {button.Name}: x={pos.X:0.0}, width={button.Bounds.Width:0.0}");
    }
    var strip = (StackPanel)tabs.Content!;
    if (strip.Children.Count != 3) throw new InvalidOperationException("Expected three rendered tabs.");
    foreach (var tab in strip.Children)
    {
        tab.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var pos = tab.TranslatePoint(default, tabs)!.Value;
        if (pos.X < -1 || pos.X + tab.Bounds.Width > tabs.Viewport.Width + 1)
            throw new InvalidOperationException($"Tab unreachable: {pos} {tab.Bounds} at scale {scale}.");
        Console.WriteLine($"  tab x={pos.X:0.0}, width={tab.Bounds.Width:0.0}, actual height={tab.Bounds.Height:0.0}");
    }

    overview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    var hostList = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "SessionOverviewList");
    var hostToggle = NamedButton("OverviewHostToggle");
    if (hostList.IsEffectivelyVisible || !hostToggle.IsEffectivelyVisible ||
        !window.GetVisualDescendants().OfType<Button>().Any(b => b.Name?.StartsWith("OverviewPane_") == true && b.IsEffectivelyVisible))
        throw new InvalidOperationException("Overview did not show the screen tree.");
    hostToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    if (!hostList.IsEffectivelyVisible) throw new InvalidOperationException("Host inventory did not open.");
    hostToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    var inspect = NamedButton("ToggleInspector");
    inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    var dock = window.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "InspectorDock");
    var side = window.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "WorkspaceSidebar");
    var slider = window.GetVisualDescendants().OfType<Slider>().Single(c => c.Name == "InspectorCpuLimit");
    var applyCpu = NamedButton("InspectorApplyCpu");
    if (side.IsVisible || !dock.IsVisible || slider.IsEnabled || applyCpu.IsEnabled ||
        slider.Bounds.Width <= 0 || applyCpu.Bounds.Width <= 0 ||
        applyCpu.TranslatePoint(default, dock)!.Value.X + applyCpu.Bounds.Width > dock.Bounds.Width + 1)
        throw new InvalidOperationException("Narrow inspector unavailable or unsafe without a session.");
    inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    overview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    title.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    var modal = window.OwnedWindows.Single(w => w.Title == "Terminal theme" && w.IsVisible);
    SetScaling(modal, scale);
    var choices = modal.GetVisualDescendants().OfType<ListBox>().Single(x => x.Name == "ThemeChoices");
    var apply = modal.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "ApplyTheme");
    var cancel = modal.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "CancelTheme");
    foreach (var control in new Control[] { choices, apply, cancel })
    {
        var pos = control.TranslatePoint(default, modal)!.Value;
        if (pos.X < 0 || pos.Y < 0 || pos.X + control.Bounds.Width > modal.ClientSize.Width ||
            pos.Y + control.Bounds.Height > modal.ClientSize.Height || control.Bounds.Height <= 0)
            throw new InvalidOperationException($"Clipped {control.Name}: {pos} {control.Bounds}");
    }
    if (choices.ItemCount != 8) throw new InvalidOperationException("Theme choices missing.");
    Console.WriteLine($"  modal scale={modal.RenderScaling} client={modal.ClientSize}, choices={choices.ItemCount}, apply/cancel in bounds");
    choices.SelectedIndex = 2;
    cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    if (modal.IsVisible) throw new InvalidOperationException("Cancel did not close the modal.");
    var interaction = (Window)Activator.CreateInstance(windowType, Members, null, [true], null)!;
    interaction.Width = 740;
    interaction.Height = 440;
    interaction.Show();
    SetScaling(interaction, scale);
    WorkspaceInteractionChecks.Run(interaction);
    interaction.Close();

    var overflow = (Window)Activator.CreateInstance(windowType, Members, null, [true], null)!;
    overflow.Width = 740;
    overflow.Height = 440;
    overflow.Show();
    SetScaling(overflow, scale);
    var client = windowType.GetField("controller", Members)!.GetValue(overflow)!;
    var many = Enumerable.Range(1, 8).Select(i => new SessionInfo(Guid.NewGuid(), "powershell",
        11000 + i, 1, 1, true, false)).ToArray();
    client.GetType().GetProperty("Sessions", Members)!.SetValue(client, many);
    var row = overflow.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "ScreenRow");
    for (var index = 0; index < many.Length; index++)
    {
        windowType.GetMethod("RefreshWorkspace", Members)!.Invoke(overflow, [many[index]]);
        Dispatcher.UIThread.RunJobs();
        if (row.IsVisible != (index > 0)) throw new InvalidOperationException("Screen overflow visibility.");
        if (index == 0) continue;
        var viewport = row.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "ScreenNavigation");
        var buttons = (StackPanel)viewport.Content!;
        if (buttons.Children.Count != index + 1) throw new InvalidOperationException("Screen count mismatch.");
        foreach (var tab in buttons.Children)
        {
            tab.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var pos = tab.TranslatePoint(default, viewport)!.Value;
            if (pos.X < -1 || pos.X + tab.Bounds.Width > viewport.Viewport.Width + 1)
                throw new InvalidOperationException($"Clipped screen at {scale}, count {index + 1}.");
        }
    }
    var explorer = overflow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ToggleSessionOverview");
    explorer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    var tree = overflow.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "OverviewScreens");
    Button[] Rows(string prefix) => tree.GetVisualDescendants().OfType<Button>()
        .Where(b => b.Name?.StartsWith(prefix) == true).ToArray();
    if (Rows("OverviewScreen_").Length != 8 || Rows("OverviewPane_").Length != 1 ||
        Rows("OverviewScreen_").Any(b => b.Bounds.Height > 27) ||
        tree.GetVisualDescendants().OfType<TextBlock>().Any(label =>
            label.Text?.Contains("PID") == true || label.Text is "1 pane" or "Saved"))
        throw new InvalidOperationException("Expected eight compact screens and only the active branch expanded.");
    var firstToggle = Rows("OverviewToggle1_")[0];
    firstToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    if (Rows("OverviewPane_").Length != 2) throw new InvalidOperationException("Explorer expansion failed.");
    Rows("OverviewToggle1_")[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Dispatcher.UIThread.RunJobs();
    if (Rows("OverviewPane_").Length != 1) throw new InvalidOperationException("Explorer collapse failed.");
    Console.WriteLine($"PASS compact Explorer, eight screens, active branch and manual disclosure at {scale}");
    overflow.Close();
    Console.WriteLine($"PASS headless 1–8 screens, overflow and reachability at {scale}");
}
