using AL.Desktop;
using AL.Extensions;
using AL.Session.Contracts;

var themeRegistry = AL.Commands.CapabilityRegistry.ForDesktop(TerminalTheme.All.Select(t => t.Name).ToArray());
var expectedSchema = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IT-0012-capabilities.json"));
if (expectedSchema.ReplaceLineEndings("\n").TrimEnd() != themeRegistry.ExportSchema().ReplaceLineEndings("\n"))
    throw new InvalidOperationException("The Desktop theme catalog differs from the published command schema.");

// No test reads the managed settings of this computer.
AgentSignInChecks.ReadSettings = (adapter, account) =>
    AL.Agents.AgentLoginSettings.Read(adapter, account, new(AppContext.BaseDirectory, (_, _, _) => null));

await SessionCallFailureChecks.RunAsync();
await FailureLogChecks.RunAsync();
SingleInstanceChecks.Run();
await PreferencesFallbackChecks.RunAsync();
PaneDisplayNameChecks.Run();
SelectionPaletteChecks.Run();
DockLayoutChecks.Run();
CommandRegistryChecks.Run();
await ScreenMoveCoordinatorChecks.RunAsync();
SessionFrameChecks.Run();
WorkspaceStartupChecks.Run();
WorkspaceMarkerChecks.Run();
await WindowSnapshotWriterChecks.RunAsync();
await SnapshotCloseChecks.RunAsync();
await SshAttemptChecks.RunAsync();
await SshLossChecks.RunAsync();
await SessionControlChecks.RunAsync();
EndedPaneRuleChecks.Run();
ClosedScreensChecks.Run();
CursorAppearanceChecks.Run();
VocabularyChecks.Run();
WindowNavigationChecks.Run();
ResourceFormattingChecks.Run();
TerminalPaintChecks.Run();
PaletteStripeChecks.Run();
BudgetChecks.Run();
BudgetDraftChecks.Run();
await CpuRefusalChecks.RunAsync();
await LiveCpuTargetChecks.RunAsync();
await ResourceRoutingChecks.RunAsync();
TabCpuChecks.Run();
await TerminalLimitChecks.RunAsync();
await PaletteChecks.RunAsync();
await PaletteOrderChecks.RunAsync();
await ContributedCommandChecks.RunAsync();
await DevModeChecks.RunAsync();
BenchChecks.Run();
ChaosChecks.Run();
await StressChecks.RunAsync();
DevToolsChecks.Run();
await BenchRunnerChecks.RunAsync();
SettingsSearchChecks.Run();
AskProviderChecks.Run();
SharingPolicyChecks.Run();
await AskFlowChecks.RunAsync();
await AskVoiceChecks.RunAsync();
await ActivityListChecks.RunAsync();
AssistantChecks.Run();
AssistantVoiceCueChecks.Run();
AssistantEndpointChecks.Run();
VoiceDeviceChecks.Run();
VoiceRuntimeChecks.Run();
await VoiceProtocolChecks.RunAsync();
await VoiceRecordingChecks.RunAsync();
await AskVoiceNoticeChecks.RunAsync();
await AgentAccountsChecks.RunAsync();
await AgentStartChecks.RunAsync();
await AgentExecutableLookupChecks.RunAsync();
TerminalArchiveChecks.Run();
RecoveryProfileChecks.Run();
AgentResumeChecks.Run();
await AgentHistoryChecks.RunAsync();
AgentHistorySourceChecks.Run();
await SavedAccountShellChecks.RunAsync();
await ShellChecks.RunAsync();
await AgentStateChecks.RunAsync();
AgentAttentionChecks.Run();
BackgroundTerminalChecks.Run();
CloseRuleChecks.Run();
HomeChecks.Run();
RecoveryStateChecks.Run();
TerminalRowChecks.Run();
WindowsRdpLauncherChecks.Run();
ConnectionCatalogChecks.Run();
TerminalFolderChecks.Run();
TerminalMouseChecks.Run();
TerminalSelectionChecks.Run();
TerminalScrollbackChecks.Run();
TerminalPointerChecks.Run();
TerminalKeysChecks.Run();
TerminalLinkHoverChecks.Run();
TerminalCursorBlinkChecks.Run();
TerminalLinkChecks.Run();
TerminalLocationTextChecks.Run();
ContextActionChecks.Run();
await TaskReviewChecks.RunAsync();
OutputToolsChecks.Run();
QuickLookChecks.Run();
SessionRecipeChecks.Run();
TerminalLocationsChecks.Run();
FileLocationPreviewChecks.Run();
WordSelectionChecks.Run();
DroppedPathsChecks.Run();
LocalFilesChecks.Run();
FileTransferChecks.Run();
await FileCommandsChecks.RunAsync();
await PromptJumpChecks.RunAsync();
await PastePartsChecks.RunAsync();
await InputScopesChecks.RunAsync();
WindowPhaseChecks.Run();

Equal("safe\n    end[31m", TerminalInput.CleanPaste("safe\r\n\tend\u001b[31m\u009b\u0003"));
Equal("zażółć 界", TerminalInput.CleanPaste("zażółć 界"));
var pasteCurrent = true;
Task<string?> ReadLines() => Task.FromResult<string?>("a\r\nb");
Equal("a\nb", await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent, _ => Task.FromResult(true)));
Equal(null, await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent, _ => Task.FromResult(false)));
Equal(null, await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent, _ =>
{
    pasteCurrent = false;
    return Task.FromResult(true);
}));
Equal(null, await TerminalPaste.ReadAsync(ReadLines, () => pasteCurrent,
    _ => throw new Exception("Stale paste opened a dialog.")));
KeyEncoderChecks.Run();
await ConnectionSignalChecks.RunAsync();

try
{
    TerminalInput.CleanPaste(new string('x', TerminalInput.PasteLimit + 1));
    throw new Exception("Oversized paste was accepted.");
}
catch (InvalidOperationException error) when (error.Message.Contains("1 MiB")) { }
Equal(100_000, TerminalInput.CleanPaste(new string('x', 100_000)).Length);
Equal(null, TerminalPaste.Question(new string('x', TerminalPaste.AskAbove)));
Equal("Paste large text?", TerminalPaste.Question(new string('x', TerminalPaste.AskAbove + 1))!.Title);
Equal(true, TerminalPaste.Question("a\n" + new string('x', TerminalPaste.AskAbove)) is
    { Title: "Paste multiple lines?" } both && both.Message.Contains("65,538 characters"));

var cells = TerminalGrid.Cells("A界e\u0301", 2).ToArray();
Equal((2, 1, "A"), cells[0]);
Equal((3, 2, "界"), cells[1]);
Equal((5, 1, "e\u0301"), cells[2]);
Equal((4, 1, "x"), TerminalGrid.Cells("Ax", 2, [2, 1]).Last());

var frame = new TerminalFrame(5, 10, 4, 0, 0, true, false, false,
    [new TerminalRun(0, 0, "A界x", 0xEEEEEE, 0, CellWidths: [1, 2, 1])], ["prior"]);
Equal("ior" + Environment.NewLine + "A界x",
    TerminalGrid.Copy(frame, new CellSelection(new CellPoint(1, 3), new CellPoint(0, 2))));
Equal("A界", TerminalGrid.Copy(frame with { Alternate = true },
    new CellSelection(new CellPoint(0, 0), new CellPoint(0, 2))));
Equal("2 CHARS SELECTED", PaneFeedback.Selection(frame, new(new(1, 2), new(1, 0))));
Equal("2 LINES SELECTED", PaneFeedback.Selection(frame, new(new(1, 2), new(0, 0))));
Equal("1 CHAR", PaneFeedback.Amount("e\u0301"));
Equal("2 CHARS", PaneFeedback.Amount("😀界"));
Equal("288 LINES", PaneFeedback.Amount(string.Join("\r\n", Enumerable.Repeat("x", 288))));
Console.WriteLine("PASS pane counts for reverse selection, Unicode, wide glyphs and 288 CRLF rows");
Console.WriteLine("Desktop input and grid tests passed.");
DesktopPreferencesChecks.Run();

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}, received {actual}.");
}

// Apply replies from two lanes in an order that would otherwise re-enable stale input.
var attachment = new AttachmentState();
var first = new SessionInfo(Guid.NewGuid(), "cmd", 100, 1, 1, true, false);
attachment.Reset(first);
Equal(false, attachment.Ready);
Equal(true, attachment.Apply(new(first, frame)));
Equal(true, attachment.Ready);
attachment.Size = (80, 24);
var observer = first with { Epoch = 2, CanWrite = false };
Equal(true, attachment.Apply(new(observer, null)));
Equal(false, attachment.Ready);
Equal(-1L, attachment.Offset);
Equal(null, attachment.Size);
Equal(false, attachment.Apply(new(first, frame)));
var next = first with { Epoch = 3 };
Equal(true, attachment.Apply(new(next, null)));
Equal(false, attachment.Ready);
Equal(true, attachment.Apply(new(next, frame with { Offset = 7, BracketedPaste = true })));
Equal(true, attachment.Ready);
Equal(false, attachment.Apply(new(next, frame)));
Equal(true, attachment.Frame!.BracketedPaste);
attachment.Reset(first with { Id = Guid.NewGuid() });
Equal(false, attachment.Apply(new(next, frame)));
Equal(false, attachment.Ready);
Console.WriteLine("Desktop attachment epochs and terminal mode synchronization passed.");

await using var extensionController = new SessionController();
// The binding checks only Connection identity. These test handles are never used for IPC.
var originalConnection = new Connection(null!);
var replacementConnection = new Connection(null!);
var extensionTarget = new SessionTarget(first.Id, first.Epoch, 1);
var extensionBinding = new SessionExtensionBinding(extensionController, originalConnection, extensionTarget, first.Shell, first.ProcessId);
Equal(true, extensionBinding.IsForeground(originalConnection, extensionTarget));
Equal(false, extensionBinding.IsForeground(replacementConnection, extensionTarget));
Equal(false, extensionBinding.IsForeground(originalConnection, extensionTarget with { Activation = 2 }));
Equal(false, extensionBinding.IsForeground(originalConnection, extensionTarget with { Epoch = 2 }));
Equal(false, extensionBinding.IsForeground(originalConnection, extensionTarget with { Id = Guid.NewGuid() }));
Equal(false, extensionBinding.IsForeground(originalConnection, null));
Equal(true, extensionBinding.CanStop(originalConnection, first with { Id = Guid.NewGuid() }));
Equal(false, extensionBinding.CanStop(replacementConnection, first));
Equal(false, extensionBinding.CanStop(originalConnection, observer));
Equal(false, extensionBinding.CanStop(originalConnection, first with { Epoch = 3 }));
Console.WriteLine("Session extension bindings preserve connection, foreground activation and writer lease.");

var package = new ExtensionPackage("fixture",
    new ExtensionRegistration("fixture", "Fixture", new Version(1, 0), "win-x64", "fixture.exe", 1, 0,
        ExtensionPlacementKind.SharedWorker, false, new ExtensionLimits(250, 67108864, 1),
        [new("fixture.provider", ExtensionCapabilityKind.SessionProvider, null, null, "workspace.read", ExtensionAiExposure.Hidden),
         new("fixture.missing-permission", ExtensionCapabilityKind.SessionProvider, null, null, null, ExtensionAiExposure.Hidden),
         new("fixture.operation", ExtensionCapabilityKind.Command, "fixture.operation@1", null, null, ExtensionAiExposure.Hidden)],
        ["workspace.read"]), "manifest-digest", "executable-digest");
var grants = new HashSet<string>(StringComparer.Ordinal) { "workspace.read" };
var providerRequest = ExtensionHostService.Approve(package, grants, "fixture.provider");
Equal("fixture.provider", providerRequest.CapabilityId);
Equal(package.Root, providerRequest.PackageRoot);
Equal(package.ManifestSha256, providerRequest.ManifestSha256);
Equal(package.ExecutableSha256, providerRequest.ExecutableSha256);
Equal(true, grants.SetEquals(providerRequest.Permissions!));
Equal<Guid?>(null, providerRequest.Generation);
Equal<byte[]?>(null, providerRequest.Payload);
foreach (var (provider, permissions) in new[]
{
    ("fixture.operation", grants),
    ("fixture.missing", grants),
    ("fixture.missing-permission", grants),
    ("fixture.provider", new HashSet<string>(StringComparer.Ordinal))
})
{
    try
    {
        ExtensionHostService.Approve(package, permissions, provider);
        throw new Exception($"Invalid provider approval accepted for {provider}.");
    }
    catch (InvalidOperationException) { }
}
Console.WriteLine("Extension session approval preserves declared provider, exact grants and package identity.");

var tabs = new WorkspaceTabs();
var firstTab = new SessionInfo(Guid.NewGuid(), "cmd", 11, 0, 1, true, false);
var secondTab = firstTab with { Id = Guid.NewGuid(), ProcessId = 12 };
tabs.Sync([firstTab, secondTab], firstTab.Id);
var firstView = tabs.Views.Single();
Equal(firstTab.Id, firstView.SessionId);
Equal(false, firstView.ViewId == firstView.SessionId);
tabs.Sync([firstTab, secondTab], secondTab.Id);
var secondView = tabs.FindSession(secondTab.Id)!;
tabs.Sync([secondTab, firstTab], firstTab.Id);
Equal(true, tabs.Views.SequenceEqual([firstView, secondView]));
Equal(secondView, tabs.AdjacentView(firstView.ViewId, -1));
Equal(firstView, tabs.AdjacentView(secondView.ViewId, 1));
Equal<WorkspaceTab?>(null, tabs.RemoveView(firstTab.Id));
Equal(secondView, tabs.RemoveView(firstView.ViewId));
Equal(secondView, tabs.FindView(secondView.ViewId));
tabs.Sync([firstTab, secondTab], secondTab.Id);
Equal(secondView, tabs.Views.Single());
var otherWindow = new WorkspaceTabs();
otherWindow.Sync([secondTab], secondTab.Id);
var otherView = otherWindow.Views.Single();
Equal(secondView.SessionId, otherView.SessionId);
Equal(false, secondView.ViewId == otherView.ViewId);
Equal<WorkspaceTab?>(null, tabs.RemoveView(otherView.ViewId));
Equal(secondView, tabs.Views.Single());
tabs.Sync([], null);
Equal<WorkspaceTab?>(null, tabs.AdjacentView(null, 1));
Equal(otherView, otherWindow.Views.Single());
tabs.Sync([secondTab], secondTab.Id);
Equal(false, secondView.ViewId == tabs.Views.Single().ViewId);
Equal("pwsh", WorkspaceTabs.Preferred(["cmd", "pwsh", "powershell"]));
Equal("cmd", WorkspaceTabs.Preferred(["cmd"]));
Equal<string?>(null, WorkspaceTabs.Preferred([]));
Equal("bash", WorkspaceTabs.Preferred(["bash", "pwsh"]));
var command = new WorkspaceCommand("Toggle session overview", "", () => Task.CompletedTask);
Equal(true, command.Matches("OVER  sess"));
Equal(false, command.Matches("session end"));
Console.WriteLine("Workspace tab order, recovery, shell selection and command filtering passed.");
WorkspaceLayoutChecks.Run();
PaneHeaderLayoutChecks.Run();
ScreenFocusChecks.Run();
WorkspaceContextChecks.RunAsync().GetAwaiter().GetResult();
WorkspaceReadPresenterChecks.Run();
TerminalSearchChecks.Run();
ResourceSampleChecks.RunAsync().GetAwaiter().GetResult();
