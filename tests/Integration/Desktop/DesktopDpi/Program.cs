using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using static HeadlessScaling;

Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("D"));
var desktop = Assembly.Load("AL.Desktop");
var appType = desktop.GetType("AL.Desktop.DesktopApp")!;
AppBuilder.Configure(() => (Application)Activator.CreateInstance(appType, true)!)
    .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
// What DesktopApp does for a start with windows. A headless application has no lifetime that would end the services.
AL.Desktop.ServiceComposition.Start(TestApplication.Services);
// Measures the drawing of a terminal instead of running the checks.
if (args is ["--frames"])
{
    AL.Desktop.TerminalFrameMeasurement.Run();
    return 0;
}

// The checks run one after another on this thread, which is the one of the interface.
var windows = new OpenWindows();
var shared = new SharedWindow();
var checks = new CheckList { AfterFailure = () => windows.CloseAllBut(shared.Current) };
// A selection is a part of the checks alone.
switch (args)
{
    case ["--assistant", .. var rest]:
        checks.Add(nameof(AssistantMemoryChecks), AssistantMemoryChecks.Run);
        checks.Add(nameof(AssistantViewChecks), AssistantViewChecks.Run);
        checks.Add(nameof(OptionalFeaturesViewChecks), OptionalFeaturesViewChecks.Run);
        return await checks.RunAsync(rest);
    case ["--voice-device", .. var rest]:
        checks.Add(nameof(VoiceBackendChecks), VoiceBackendChecks.Run);
        return await checks.RunAsync(rest);
    case ["--voice", .. var rest]:
        checks.Add(nameof(VoiceChecks), VoiceChecks.Run);
        checks.Add(nameof(VoiceNoticeChecks), VoiceNoticeChecks.Run);
        return await checks.RunAsync(rest);
    case ["--limits", .. var rest]:
        checks.Add(nameof(ShellSettingsChecks), ShellSettingsChecks.Run);
        checks.Add(nameof(SettingsSaveChecks), () => SettingsSaveChecks.Run(SetScaling));
        checks.Add(nameof(TerminalLimitViewChecks), TerminalLimitViewChecks.Run);
        return await checks.RunAsync(rest);
    case ["--feedback", .. var rest]:
        checks.Add(nameof(BusyFeedbackChecks), () => BusyFeedbackChecks.Run(SetScaling));
        checks.Add(nameof(ToolFeedbackChecks), ToolFeedbackChecks.Run);
        checks.Add(nameof(StatusBarChecks), StatusBarChecks.Run);
        return await checks.RunAsync(rest);
    case ["--files", .. var rest]:
        checks.Add(nameof(FilesViewChecks), FilesViewChecks.Run);
        checks.Add(nameof(FileNavigationChecks), FileNavigationChecks.Run);
        checks.Add(nameof(FilesAssistantChecks), FilesAssistantChecks.Run);
        checks.Add(nameof(FilesLaunchChecks), FilesLaunchChecks.Run);
        checks.Add(nameof(FileCopyViewChecks), FileCopyViewChecks.Run);
        checks.Add(nameof(LargeReviewViewChecks), LargeReviewViewChecks.Run);
        return await checks.RunAsync(rest);
}

// Draws the views for before and after pictures instead of running the checks.
if (Environment.GetEnvironmentVariable("AL_VIEW_TOUR") is { Length: > 0 } tour) return ViewTour.Run(tour);

checks.Add(nameof(ServiceSetChecks), ServiceSetChecks.Run);
checks.Add(nameof(AssistantMemoryChecks), AssistantMemoryChecks.Run);
checks.Add(nameof(AssistantViewChecks), AssistantViewChecks.Run);
checks.Add(nameof(OptionalFeaturesViewChecks), OptionalFeaturesViewChecks.Run);
checks.Add(nameof(ReportedFailureChecks), ReportedFailureChecks.Run);
checks.Add(nameof(SavedDataFormatChecks), SavedDataFormatChecks.Run);
checks.Add(nameof(ScreenResizeChecks), ScreenResizeChecks.Run);
checks.Add(nameof(LayoutViewChecks), LayoutViewChecks.Run);
checks.Add(nameof(ExtensionVisibilityChecks), ExtensionVisibilityChecks.Run);
checks.Add(nameof(ToolFeedbackChecks), ToolFeedbackChecks.Run);
checks.Add(nameof(ResourceHistoryChecks), ResourceHistoryChecks.Run);
checks.Add(nameof(ScrollEdgeShadowChecks), ScrollEdgeShadowChecks.Run);
checks.Add(nameof(DevToolsChecks), DevToolsChecks.Run);
checks.Add(nameof(DevCloseChecks), DevCloseChecks.Run);
checks.Add(nameof(PaneFeedbackChecks), PaneFeedbackChecks.Run);
checks.Add(nameof(TerminalAppearanceChecks), TerminalAppearanceChecks.Run);
checks.Add(nameof(SettingsTerminalPreviewChecks), SettingsTerminalPreviewChecks.Run);
checks.Add(nameof(ModalChecks), ModalChecks.Run);
checks.Add(nameof(ShortcutSettingsChecks), ShortcutSettingsChecks.Run);
checks.Add(nameof(StartupChoiceChecks), StartupChoiceChecks.Run);
checks.Add(nameof(AL.Desktop.TerminalInputGestureChecks), AL.Desktop.TerminalInputGestureChecks.Run);
checks.Add(nameof(AL.Desktop.TerminalKeyChecks), AL.Desktop.TerminalKeyChecks.Run);
checks.Add(nameof(AL.Desktop.AltChordChecks), AL.Desktop.AltChordChecks.Run);
checks.Add(nameof(AL.Desktop.TerminalMouseViewChecks), AL.Desktop.TerminalMouseViewChecks.Run);
checks.Add(nameof(AL.Desktop.TerminalHabitViewChecks), AL.Desktop.TerminalHabitViewChecks.Run);
checks.Add(nameof(AL.Desktop.TabHabitChecks), AL.Desktop.TabHabitChecks.Run);
checks.Add(nameof(AL.Desktop.TerminalPromptViewChecks), AL.Desktop.TerminalPromptViewChecks.Run);
checks.Add(nameof(AL.Desktop.TerminalSearchViewChecks), AL.Desktop.TerminalSearchViewChecks.Run);
checks.Add(nameof(AL.Desktop.QolTextSizeChecks), AL.Desktop.QolTextSizeChecks.Run);
checks.Add("pane keyboard focus", WorkspaceInteractionChecks.CheckPaneKeyboardFocus);
checks.Add(nameof(DockChecks), DockChecks.Run);
checks.Add(nameof(DockRestoreChecks), DockRestoreChecks.Run);
checks.Add(nameof(CommandRegistryViewChecks), CommandRegistryViewChecks.Run);
checks.Add(nameof(VoiceChecks), VoiceChecks.Run);
checks.Add(nameof(VoiceNoticeChecks), VoiceNoticeChecks.Run);
// The window stays open beside the checks that follow, as the window of a person would.
checks.Add("a terminal window opens", () => { shared.Open(); });
checks.Add(nameof(BusyFeedbackChecks), () => BusyFeedbackChecks.Run(SetScaling));
checks.Add(nameof(GlyphButtonChecks), () => GlyphButtonChecks.Run(SetScaling));
checks.Add(nameof(FieldStyleChecks), () => FieldStyleChecks.Run(SetScaling));
checks.Add(nameof(PaneFocusChecks), () => PaneFocusChecks.Run(SetScaling));
checks.Add(nameof(PaneOwnershipChecks), PaneOwnershipChecks.Run);
checks.Add(nameof(PaneKindChecks), PaneKindChecks.Run);
checks.Add(nameof(ScreenOpenerChecks), ScreenOpenerChecks.Run);
checks.Add(nameof(PaneConnectionChecks), PaneConnectionChecks.Run);
checks.Add(nameof(PaneKeyChecks), PaneKeyChecks.Run);
checks.Add(nameof(AgentAccountsPageChecks), () => AgentAccountsPageChecks.Run(SetScaling));
checks.Add(nameof(AgentAccountLabelChecks), () => AgentAccountLabelChecks.Run(SetScaling));
checks.Add(nameof(AccountMenuChecks), AccountMenuChecks.Run);
checks.Add(nameof(RecoveryAccountChecks), () => RecoveryAccountChecks.Run(SetScaling));
checks.Add(nameof(RestoredAgentPaneChecks), RestoredAgentPaneChecks.Run);
checks.Add(nameof(LiveRestoreChecks), LiveRestoreChecks.Run);
checks.Add(nameof(WorkspaceToolHostChecks), WorkspaceToolHostChecks.RunAsync);
checks.Add(nameof(FilesViewChecks), FilesViewChecks.Run);
checks.Add(nameof(FileNavigationChecks), FileNavigationChecks.Run);
checks.Add(nameof(FilesAssistantChecks), FilesAssistantChecks.Run);
checks.Add(nameof(FilesLaunchChecks), FilesLaunchChecks.Run);
checks.Add(nameof(FileCopyViewChecks), FileCopyViewChecks.Run);
checks.Add(nameof(LargeReviewViewChecks), LargeReviewViewChecks.Run);
checks.Add(nameof(TerminalLocationViewChecks), TerminalLocationViewChecks.Run);
checks.Add(nameof(HomeRuleChecks), HomeRuleChecks.Run);
checks.Add(nameof(SessionPageChecks), SessionPageChecks.Run);
checks.Add(nameof(VisualConsistencyChecks), () => VisualConsistencyChecks.RunAsync(SetScaling));
checks.Add(nameof(ShellSettingsChecks), ShellSettingsChecks.Run);
checks.Add(nameof(SettingsSaveChecks), () => SettingsSaveChecks.Run(SetScaling));
checks.Add(nameof(TerminalLimitViewChecks), TerminalLimitViewChecks.Run);
checks.Add(nameof(SettingsListChecks), SettingsListChecks.Run);
checks.Add(nameof(AgentStateViewChecks), () => AgentStateViewChecks.Run(SetScaling));
checks.Add(nameof(StatusBarChecks), StatusBarChecks.Run);
checks.Add(nameof(NoticeSurfaceChecks), NoticeSurfaceChecks.Run);
checks.Add(nameof(CloseRuleViewChecks), CloseRuleViewChecks.Run);
checks.Add(nameof(CloseRuleChangeViewChecks), CloseRuleChangeViewChecks.Run);
checks.Add(nameof(CloseRuleSharedViewChecks), CloseRuleSharedViewChecks.Run);
checks.Add(nameof(CloseRuleHostViewChecks), CloseRuleHostViewChecks.Run);
checks.Add(nameof(CloseRuleBackgroundViewChecks), CloseRuleBackgroundViewChecks.Run);
checks.Add(nameof(CloseRulePaneViewChecks), CloseRulePaneViewChecks.Run);
checks.Add(nameof(CloseRuleProjectViewChecks), CloseRuleProjectViewChecks.Run);
checks.Add(nameof(CommandConsoleChecks), () => CommandConsoleChecks.Run(SetScaling));
checks.Add(nameof(AgentHistoryViewChecks), () => AgentHistoryViewChecks.Run(SetScaling));
checks.Add(nameof(BudgetNavigationChecks), () => BudgetNavigationChecks.Run(shared.Open(), SetScaling),
    reset: shared.Discard);
checks.Add(nameof(TitleBarChecks), () => TitleBarChecks.Run(SetScaling));
foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
{
    var at = scale.ToString(CultureInfo.InvariantCulture);
    checks.Add($"title bar, overview and theme dialog at scale {at}", () => ScaleChecks.Chrome(shared, scale),
        reset: shared.Discard);
    checks.Add($"pane interaction at scale {at}", () => ScaleChecks.Interaction(scale));
    checks.Add($"eight screens at scale {at}", () => ScaleChecks.EightScreens(scale));
}
checks.Add("every reported failure was declared", ReportedFailureChecks.Verify, always: true);
var result = await checks.RunAsync(args);
if (result == 0) RunData.Remove();
return result;
