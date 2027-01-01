using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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
// What DesktopApp does for a start with windows. A headless application has no lifetime that would end the services.
AL.Desktop.ServiceComposition.Start(AL.Desktop.AppServices.Current);
// Measures the drawing of a terminal instead of running the checks.
if (args is ["--frames"])
{
    AL.Desktop.TerminalFrameMeasurement.Run();
    return;
}
if (args is ["--assistant"])
{
    AssistantMemoryChecks.Run();
    AssistantViewChecks.Run();
    return;
}
if (args is ["--voice-device"])
{
    VoiceBackendChecks.Run();
    return;
}
if (args is ["--voice"])
{
    VoiceChecks.Run();
    VoiceNoticeChecks.Run();
    return;
}
if (args is ["--limits"])
{
    ShellSettingsChecks.Run();
    SettingsSaveChecks.Run(SetScaling);
    TerminalLimitViewChecks.Run();
    return;
}
if (args is ["--panes"])
{
    PaneKindChecks.Run();
    PaneOwnershipChecks.Run();
    return;
}
if (args is ["--feedback"])
{
    BusyFeedbackChecks.Run(SetScaling);
    ToolFeedbackChecks.Run();
    StatusBarChecks.Run();
    return;
}
if (args is ["--files"])
{
    FilesViewChecks.Run();
    FilesLaunchChecks.Run();
    FileCopyViewChecks.Run();
    LargeReviewViewChecks.Run();
    return;
}
// Draws the views for before and after pictures instead of running the checks.
if (Environment.GetEnvironmentVariable("AL_VIEW_TOUR") is { Length: > 0 } tour)
{
    Environment.ExitCode = ViewTour.Run(tour);
    return;
}
ServiceSetChecks.Run();
AssistantMemoryChecks.Run();
AssistantViewChecks.Run();
ReportedFailureChecks.Run();
SavedDataFormatChecks.Run();
ScreenResizeChecks.Run(desktop);
LayoutViewChecks.Run();
ExtensionVisibilityChecks.Run();
ToolFeedbackChecks.Run();
ResourceHistoryChecks.Run();
ScrollEdgeShadowChecks.Run();
DevToolsChecks.Run();
PaneFeedbackChecks.Run();
TerminalAppearanceChecks.Run();
SettingsTerminalPreviewChecks.Run();
ModalChecks.Run();
ShortcutSettingsChecks.Run();
StartupChoiceChecks.Run();
AL.Desktop.TerminalInputGestureChecks.Run();
AL.Desktop.TerminalKeyChecks.Run();
AL.Desktop.AltChordChecks.Run();
AL.Desktop.TerminalMouseViewChecks.Run();
AL.Desktop.TerminalHabitViewChecks.Run();
AL.Desktop.TabHabitChecks.Run();
AL.Desktop.TerminalPromptViewChecks.Run();
AL.Desktop.TerminalSearchViewChecks.Run();
AL.Desktop.QolTextSizeChecks.Run();
WorkspaceInteractionChecks.CheckPaneKeyboardFocus();
DockChecks.Run();
DockRestoreChecks.Run();
CommandRegistryViewChecks.Run();
VoiceChecks.Run();
VoiceNoticeChecks.Run();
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
BusyFeedbackChecks.Run(SetScaling);
GlyphButtonChecks.Run(SetScaling);
FieldStyleChecks.Run(SetScaling);
PaneFocusChecks.Run(SetScaling);
PaneOwnershipChecks.Run();
PaneKindChecks.Run();
PaneKeyChecks.Run();
AgentAccountsPageChecks.Run(SetScaling);
AgentAccountLabelChecks.Run(SetScaling);
AccountMenuChecks.Run();
RecoveryAccountChecks.Run(SetScaling);
RestoredAgentPaneChecks.Run();
LiveRestoreChecks.Run();
await WorkspaceToolHostChecks.RunAsync();
FilesViewChecks.Run();
FilesLaunchChecks.Run();
FileCopyViewChecks.Run();
LargeReviewViewChecks.Run();
TerminalLocationViewChecks.Run();
HomeRuleChecks.Run();
SessionPageChecks.Run();
await VisualConsistencyChecks.RunAsync(SetScaling);
ShellSettingsChecks.Run();
SettingsSaveChecks.Run(SetScaling);
TerminalLimitViewChecks.Run();
SettingsListChecks.Run();
AgentStateViewChecks.Run(SetScaling);
StatusBarChecks.Run();
NoticeSurfaceChecks.Run();
CloseRuleViewChecks.Run();
CommandConsoleChecks.Run(SetScaling);
AgentHistoryViewChecks.Run(SetScaling);
BudgetNavigationChecks.Run(window, SetScaling);
TitleBarChecks.Run(SetScaling);
var controller = windowType.GetField("controller", Members)!.GetValue(window)!;
SessionInfo[] sessions =
[
    new(Guid.NewGuid(), "powershell", 10001, 1, 1, true, false),
    new(Guid.NewGuid(), "pwsh", 10002, 1, 1, true, false),
    new(Guid.NewGuid(), "cmd", 10003, 1, 1, true, false)
];
controller.GetType().GetProperty("Sessions", Members)!.SetValue(controller, sessions);
var screenRow = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ScreenRow");
foreach (var session in sessions)
    ((AL.Desktop.TerminalWindow)window).RefreshInventory(sessions, session, connected: true);
Dispatcher.UIThread.RunJobs();

foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
{
    SetScaling(window, scale);
    ((AL.Desktop.TerminalWindow)window).RefreshInventory(sessions, sessions[^1], connected: true);
    Dispatcher.UIThread.RunJobs();
    Button NamedButton(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
    var preferences = NamedButton("ToggleSettings");
    var overview = NamedButton("ToggleSessionOverview");
    var commands = NamedButton("OpenCommandPalette");
    var full = NamedButton("ToggleFullScreen");
    var add = NamedButton("NewTerminalTab");
    var screenOptions = NamedButton("NewTabOptions");
    var chrome = window.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "WorkspaceChrome");
    if (Math.Abs(chrome.Bounds.Height - 34) > 1)
        throw new InvalidOperationException($"Unexpected chrome height: {chrome.Bounds.Height}.");
    var tabs = window.GetVisualDescendants().OfType<ScrollViewer>()
        .Single(s => s.Name == "ScreenNavigation");
    var top = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "SessionNavigation");
    if (Math.Abs(screenRow.Bounds.Height - 26) > 1 || top.Bounds.Width <= 0 ||
        screenRow.TranslatePoint(default, window)!.Value.Y < chrome.Bounds.Height - 1 ||
        top.GetVisualDescendants().OfType<Button>().Count(b => b.Name?.StartsWith("FullSessionTab_") == true) != 1)
        throw new InvalidOperationException("Expected one session above three screens.");
    var pixelSize = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
    using var bitmap = new RenderTargetBitmap(pixelSize, new Vector(scale * 96, scale * 96));
    bitmap.Render(window);
    Console.WriteLine($"scale={window.RenderScaling} client={window.ClientSize} pixels={bitmap.PixelSize} tabs={tabs.Extent}/{tabs.Viewport} offset={tabs.Offset.X:0.0}");
    foreach (var button in new[] { add, screenOptions, overview, preferences, commands, NamedButton("ToggleInspector"), full })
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
        throw new InvalidOperationException($"Overview did not show the screen tree. Host={hostList.IsEffectivelyVisible}, toggle={hostToggle.IsEffectivelyVisible}, scale={scale}.");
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
    // Without a terminal there are no limits to show or change.
    if (side.IsVisible || !dock.IsVisible || slider.IsEnabled || applyCpu.IsEnabled ||
        slider.IsEffectivelyVisible || applyCpu.IsEffectivelyVisible)
        throw new InvalidOperationException("Narrow inspector unavailable or unsafe without a session.");
    inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if (side.IsVisible) overview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    // The palette command that opens this dialog belongs to the window's own theme; the title bar has no button for it.
    _ = (Task)windowType.GetMethod("ChooseTheme", Members)!.Invoke(window, null)!;
    Dispatcher.UIThread.RunJobs();
    var dialog = AL.Desktop.AlDialogHost.For(window);
    var modal = dialog.Title == "Theme for this window" ? dialog.Surface! : throw new InvalidOperationException("Theme dialog missing.");
    window.UpdateLayout();
    if (window.OwnedWindows.Any(w => w.IsVisible)) throw new InvalidOperationException("The modal opened a native window.");
    var choices = modal.GetVisualDescendants().OfType<ListBox>().Single(x => x.Name == "ThemeChoices");
    var apply = modal.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "ApplyTheme");
    var cancel = modal.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "CancelTheme");
    foreach (var control in new Control[] { choices, apply, cancel })
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var pos = control.TranslatePoint(default, modal)!.Value;
        if (pos.X < 0 || pos.Y < 0 || pos.X + control.Bounds.Width > modal.Bounds.Size.Width ||
            pos.Y + control.Bounds.Height > modal.Bounds.Size.Height + 1 || control.Bounds.Height <= 0)
            throw new InvalidOperationException($"Clipped {control.Name}: {pos} {control.Bounds}");
    }
    if (choices.ItemCount != 9) throw new InvalidOperationException("Theme choices missing.");
    Console.WriteLine($"  modal scale={window.RenderScaling} client={modal.Bounds.Size}, choices={choices.ItemCount}, apply/cancel in bounds");
    choices.SelectedIndex = 2;
    window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
    window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
    Dispatcher.UIThread.RunJobs();
    if (dialog.Surface is not null) throw new InvalidOperationException("Escape did not close the modal.");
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
        ((AL.Desktop.TerminalWindow)overflow).RefreshInventory(many, many[index], connected: true);
        Dispatcher.UIThread.RunJobs();
        if (!row.IsVisible) throw new InvalidOperationException("Screen overflow visibility.");
        var viewport = row.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "ScreenNavigation");
        var buttons = (StackPanel)viewport.Content!;
        if (buttons.Children.Count != index + 1) throw new InvalidOperationException("Screen count mismatch.");
        // The newest screen is the active one and is in view before anything scrolls by hand.
        overflow.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var newest = buttons.Children[^1];
        var shown = newest.TranslatePoint(default, viewport)!.Value;
        if (shown.X < -1 || shown.X + newest.Bounds.Width > viewport.Viewport.Width + 1)
            throw new InvalidOperationException($"The new screen is out of view at {scale}, count {index + 1}.");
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
ReportedFailureChecks.Verify();
RunData.Remove();
