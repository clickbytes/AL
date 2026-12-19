# AL — docelowe drzewo repozytorium

Propozycja na podstawie drzewa roboczego z 19.12.2026. Ścieżki pokazują stan po migracji. Układ 35 projektów wdrożono w [AL.slnx](../../AL.slnx). TXT i CSV zachowują plan sprzed migracji. Rozbieżności w nazwach plików wewnątrz projektów rozstrzyga bieżący kod. [Wyniki](../evidence/IT-0011B/refactor.md).

[Pełne drzewo TXT](REPO-TREE-FULL.txt) · [Mapa zmian CSV](REPO-TREE-MAP.csv) · [Uzasadnienie i kolejność prac](REPO-STRUCTURE-REVIEW.md) · [Wyniki eksperymentów i poprawki do planu](REPO-ARCHITECTURE-RESEARCH.md)

**Przed użyciem mapy CSV** uwzględnić [próbę publikacji](REPO-RUNTIME-STUDY.md). Ścieżka `tools/r02/hosts.ps1` musi pozostać dostępna dla starszych klientów. Zmiany nazw części `TerminalWindow` oznaczają osobne prace nad odpowiedzialnością i wymagają testów.

**Jak czytać drzewo** — znak [+] oznacza nowy plik, liczba w nawiasie oznacza liczbę plików w zwiniętym katalogu. CSV obejmuje zmieniane ścieżki i nowe pliki. Pełny TXT obejmuje również niezmienione pliki, w tym archiwa. Foldery grupujące nie tworzą automatycznie nowych projektów .NET.

## Widok główny

```text
AL/
├── docs/
│   ├── adr/
│   ├── evidence/
│   ├── handoffs/
│   ├── mockups/
│   ├── plans/
│   ├── ROADMAP.md
│   ├── SOFTWAREGRAPH.md
│   └── VALIDATION.md
├── spikes/
│   ├── AL.AotProbe/
│   ├── AL.BindingProbe/
│   ├── AL.CombinedCommitProbe/
│   ├── AL.CommitProbe/
│   ├── AL.DetachProbe/
│   ├── AL.GroupCommitProbe/
│   ├── AL.IdentityProbe/
│   ├── AL.IpcProbe/
│   ├── AL.JobEventsProbe/
│   ├── AL.LiveIpcProbe/
│   ├── AL.PackedIpcProbe/
│   ├── AL.PidHistory/
│   ├── AL.PtyProbe/
│   ├── AL.ReserveProbe/
│   ├── AL.StdinProbe/
│   ├── AL.StreamProbe/
│   ├── AL.StreamProfile/
│   ├── AL.VtCases/
│   ├── AL.VtPadding/
│   └── AL.VtProbe/
├── src/
│   ├── Apps/
│   ├── Features/
│   ├── Modules/
│   ├── Sessions/
│   └── Terminal/
├── tests/
│   ├── Integration/
│   ├── PublishedAot/
│   └── Unit/
├── tools/
│   ├── aot-offline/
│   ├── CodeGraphCheck/
│   ├── r00/
│   ├── r01/
│   ├── r02/
│   └── SoftwareGraph/  [submoduł]
├── .gitattributes
├── .gitignore
├── .gitmodules
├── AGENTS.md
├── AL.slnx  [+]
├── CLONING.md
├── README.md
├── run-debug.ps1
├── run-debug.sh
├── run.ps1
├── run.sh
└── START.MD
```

## Projekty i zależności

```text
src/
├── Apps/
│   ├── AL.Desktop/
│   └── AL.SessionHost/
├── Features/
│   ├── AL.Commands/
│   ├── AL.Discovery/
│   ├── AL.Extensions/
│   ├── AL.Resources/
│   └── AL.Workspaces/
├── Modules/
│   ├── AL.Contracts/
│   ├── AL.Modules.Core/
│   └── AL.Runtime/
├── Sessions/
│   ├── AL.Session.Client/
│   ├── AL.Session.Contracts/
│   └── AL.Session.Transport/
└── Terminal/
    └── AL.Terminal/
```

- **Modules** zawiera wspólny dla modułów AL cykl życia, kontrakty operacji i host statyczny. AL.Modules.Core jest jedynym nowym projektem. Nie zależy od aplikacji, modułów Grid i Display ani od zewnętrznego checkoutu. AL.Contracts zależy od Abstractions z ModuleApps. AL.Runtime składa implementacje i obsługuje brokera. Dispatch i BuiltIns pozostają folderami Runtime do czasu pojawienia się drugiego hosta.
- **Apps** zawiera dwa punkty wejścia produktu. Desktop korzysta z klienta sesji. SessionHost odpowiada za procesy i egzekwowanie zasad. Broker R01 zachowuje własny punkt wejścia w AL.Runtime.
- **Sessions** zawiera kontrakty, transport i klienta. TerminalFrame i TerminalRun przechodzą z SessionTypes.cs do osobnych plików bez zmiany formatu danych. Terminal i SessionHost używają interfejsów Providers.
- **Features** grupuje biblioteki funkcjonalne. **Terminal** izoluje integrację Windows, ConPTY i silnik terminala. Nazwy assembly i EXE pozostają stabilne.

## Kod produkcyjny

W Desktop klasy z końcówką Actions oraz kontrolery i adaptery przejmują odpowiedzialności części TerminalWindow. To zmiany kodu. Samo przeniesienie plików partial nie rozdzieli stanu. WindowSnapshotWriter przejmuje harmonogram zapisu z TerminalWindow.Snapshots.cs, a WindowRestoreAdapter odpowiada za widoki przy odtwarzaniu.

```text
src/
├── Apps/
│   ├── AL.Desktop/
│   │   ├── Commands/
│   │   │   ├── AlcCommandRunner.cs
│   │   │   ├── AlcShortcutBindings.cs
│   │   │   ├── CommandBindings.cs
│   │   │   ├── CommandInputBar.cs
│   │   │   ├── CommandPalette.cs
│   │   │   └── CommandsPanel.cs
│   │   ├── Diagnostics/
│   │   │   ├── Extensions/
│   │   │   │   ├── ExtensionProbe.Budget.cs
│   │   │   │   ├── ExtensionProbe.cs
│   │   │   │   ├── ExtensionProbe.Provider.cs
│   │   │   │   └── ExtensionProbe.Session.cs
│   │   │   ├── Workspaces/
│   │   │   │   ├── PaneWorkspaceProbe.cs
│   │   │   │   ├── PaneWorkspaceProbe.Screens.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.Archive.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.Budgets.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.Catalog.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.Isolation.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.Manager.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.NewSession.cs
│   │   │   │   ├── WorkspaceSnapshotProbe.Resume.cs
│   │   │   │   └── WorkspaceSnapshotProbe.ToolReview.cs
│   │   │   ├── CliLaunchProbe.cs
│   │   │   ├── DesktopProbe.cs
│   │   │   ├── LifecycleProbe.cs
│   │   │   ├── ListingProbe.cs
│   │   │   ├── PaintObservation.cs
│   │   │   ├── PerformanceProbe.cs
│   │   │   ├── PreviewProbe.cs
│   │   │   ├── ToolNavigationProbe.cs
│   │   │   └── VimProbe.cs
│   │   ├── Extensions/
│   │   │   ├── ExtensionHostService.cs
│   │   │   └── ExtensionsActions.cs
│   │   ├── Resources/
│   │   │   ├── Budgets/
│   │   │   │   ├── BudgetController.cs
│   │   │   │   ├── BudgetDraft.cs
│   │   │   │   ├── BudgetHostSummary.cs
│   │   │   │   ├── BudgetNavigator.cs
│   │   │   │   ├── BudgetReadings.cs
│   │   │   │   ├── BudgetWindow.cs
│   │   │   │   ├── CpuBudgetPlanner.cs
│   │   │   │   ├── DomainsActions.cs
│   │   │   │   └── SessionCpuLimit.cs
│   │   │   └── Monitoring/
│   │   │       ├── ResourceDisplay.cs
│   │   │       ├── ResourceFormatting.cs
│   │   │       ├── ResourceInspector.cs
│   │   │       ├── ResourcesActions.cs
│   │   │       ├── ResourceSampleCoordinator.cs
│   │   │       ├── ResourcesView.cs
│   │   │       └── ResourceViewState.cs
│   │   ├── Sessions/
│   │   │   ├── Hosts/
│   │   │   │   ├── HostBrowser.cs
│   │   │   │   ├── HostManager.cs
│   │   │   │   └── SessionHostInventory.cs
│   │   │   ├── Launch/
│   │   │   │   ├── DiscoveryActions.cs
│   │   │   │   ├── FoldersActions.cs
│   │   │   │   ├── ProfilesActions.cs
│   │   │   │   └── TerminalFolders.cs
│   │   │   ├── Overview/
│   │   │   │   ├── ExplorerMenu.cs
│   │   │   │   ├── SessionInspectorView.cs
│   │   │   │   ├── SessionOverviewPresenter.cs
│   │   │   │   └── SessionOverviewView.cs
│   │   │   ├── Recovery/
│   │   │   │   ├── RecoverScreenActions.cs
│   │   │   │   ├── RecoveryHubActions.cs
│   │   │   │   ├── RecoverySettingsActions.cs
│   │   │   │   ├── RecoveryToolActions.cs
│   │   │   │   ├── SessionRecoveryCoordinator.cs
│   │   │   │   └── SessionRecoveryProfile.cs
│   │   │   ├── AttachmentState.cs
│   │   │   ├── Connection.cs
│   │   │   ├── DetachActions.cs
│   │   │   ├── SessionController.cs
│   │   │   └── SessionTabsActions.cs
│   │   ├── Settings/
│   │   │   ├── DesktopPreferencesStore.cs
│   │   │   ├── SettingsPresenter.cs
│   │   │   └── SettingsView.cs
│   │   ├── Shell/
│   │   │   ├── Dialogs/
│   │   │   │   ├── AlDialogHost.cs
│   │   │   │   └── TerminalWindow.Dialogs.cs
│   │   │   ├── TerminalWindow.Chrome.cs
│   │   │   ├── TerminalWindow.cs
│   │   │   ├── TerminalWindow.Layout.cs
│   │   │   ├── TerminalWindow.Startup.cs
│   │   │   ├── TerminalWindow.Tools.cs
│   │   │   └── WorkspaceToolHost.cs
│   │   ├── Terminal/
│   │   │   ├── Archive/
│   │   │   │   ├── ArchiveProtection.cs
│   │   │   │   ├── TerminalArchiveCoordinator.cs
│   │   │   │   └── TerminalArchiveStore.cs
│   │   │   ├── Search/
│   │   │   │   ├── TerminalSearch.cs
│   │   │   │   └── TerminalSearchPanel.cs
│   │   │   ├── TerminalGrid.cs
│   │   │   ├── TerminalInput.cs
│   │   │   ├── TerminalPainter.cs
│   │   │   ├── TerminalTheme.cs
│   │   │   ├── TerminalView.cs
│   │   │   └── ThemeController.cs
│   │   ├── Workspaces/
│   │   │   ├── Catalog/
│   │   │   │   ├── WorkspaceCatalogPresenter.cs
│   │   │   │   ├── WorkspaceCatalogView.cs
│   │   │   │   └── WorkspaceThumbnail.cs
│   │   │   ├── Panes/
│   │   │   │   ├── PaneController.cs
│   │   │   │   ├── PaneFeedback.cs
│   │   │   │   ├── PaneFooter.cs
│   │   │   │   ├── PaneHeader.cs
│   │   │   │   ├── PaneWorkspaceWindow.cs
│   │   │   │   └── WorkspacePaneView.cs
│   │   │   ├── Screens/
│   │   │   │   ├── LayoutsView.cs
│   │   │   │   ├── ScreenController.cs
│   │   │   │   ├── ScreenLayoutState.cs
│   │   │   │   ├── ScreenLayoutView.cs
│   │   │   │   ├── ScreenMoveCoordinator.cs
│   │   │   │   ├── WorkspaceLayout.cs
│   │   │   │   └── WorkspaceLayoutView.cs
│   │   │   ├── Snapshots/
│   │   │   │   ├── PaneWorkspaceSnapshotMapper.cs
│   │   │   │   ├── PaneWorkspaceWindow.Snapshots.cs
│   │   │   │   ├── WindowRestoreAdapter.cs
│   │   │   │   ├── WindowSnapshotWriter.cs  [+]
│   │   │   │   ├── WorkspaceRestoreCoordinator.cs
│   │   │   │   ├── WorkspaceSaveQueue.cs
│   │   │   │   └── WorkspaceSnapshotDialog.cs
│   │   │   ├── WorkspaceContext.cs
│   │   │   ├── WorkspaceStorage.cs
│   │   │   ├── WorkspaceStyle.cs
│   │   │   └── WorkspaceTabs.cs
│   │   ├── AL.Desktop.csproj
│   │   ├── packages.lock.json
│   │   ├── Program.cs
│   │   ├── README.md
│   │   └── THIRD-PARTY.md
│   └── AL.SessionHost/
│       ├── Extensions/
│       │   ├── ExtensionWorkers.Backoff.cs
│       │   ├── ExtensionWorkers.Commands.cs
│       │   ├── ExtensionWorkers.cs
│       │   └── SessionDirectory.ExtensionProviders.cs
│       ├── Hosting/
│       │   ├── ClientRegistry.cs
│       │   └── OwnerLifetime.cs
│       ├── Policies/
│       │   ├── CliLaunchPolicy.cs
│       │   ├── CommandPolicy.cs
│       │   └── SessionDomainPolicy.cs
│       ├── Sessions/
│       │   ├── OwnedSession.cs
│       │   ├── ResumeOwnerEvidenceLedger.cs
│       │   └── SessionDirectory.cs
│       ├── AL.SessionHost.csproj
│       └── Program.cs
├── Features/
│   ├── AL.Commands/
│   │   ├── Capabilities/
│   │   │   ├── CapabilityRegistry.cs
│   │   │   └── CapabilitySchema.cs
│   │   ├── Language/
│   │   │   ├── AlcDispatcher.cs
│   │   │   ├── AlcHistory.cs
│   │   │   └── AlcParser.cs
│   │   └── AL.Commands.csproj
│   ├── AL.Discovery/
│   │   ├── Resume/
│   │   │   ├── ResumeAttemptStore.cs
│   │   │   ├── ResumeCoordinator.cs
│   │   │   └── ResumeReconciliation.cs
│   │   ├── AL.Discovery.csproj
│   │   └── CliDiscovery.cs
│   ├── AL.Extensions/
│   │   ├── Packages/
│   │   │   ├── ExtensionManifest.cs
│   │   │   ├── ExtensionManifestReader.cs
│   │   │   ├── ExtensionPackage.cs
│   │   │   └── ExtensionPackagePaths.cs
│   │   ├── AL.Extensions.csproj
│   │   └── ExtensionProtocol.cs
│   ├── AL.Resources/
│   │   ├── AL.Resources.csproj
│   │   └── ResourceAdmission.cs
│   └── AL.Workspaces/
│       ├── Layout/
│       │   └── WorkspaceScreenLayout.cs
│       ├── Persistence/
│       │   └── Sqlite/
│       │       ├── ResumeSqliteStore.cs
│       │       ├── WorkspaceBudgetStore.cs
│       │       ├── WorkspaceCatalogStore.cs
│       │       ├── WorkspaceRecoveryStore.cs
│       │       └── WorkspaceSnapshotStore.cs
│       ├── Restore/
│       │   ├── WorkspaceAttachPlan.cs
│       │   └── WorkspaceRestorePlanner.cs
│       ├── Snapshots/
│       │   ├── WorkspaceSnapshot.cs
│       │   ├── WorkspaceSnapshotCodec.cs
│       │   └── WorkspaceSnapshotValidation.cs
│       ├── AL.Workspaces.csproj
│       ├── packages.lock.json
│       └── packages.win-x64.aot.lock.json
├── Modules/
│   ├── AL.Contracts/
│   │   ├── Grid/
│   │   │   ├── Grid.cs
│   │   │   └── TerminalJson.cs
│   │   └── AL.Contracts.csproj
│   ├── AL.Modules.Core/
│   │   ├── AL.Modules.Core.csproj  [+]
│   │   ├── ModuleContracts.cs
│   │   ├── ModuleGraph.cs
│   │   └── ModuleHost.cs
│   └── AL.Runtime/
│       ├── Authorization/
│       │   ├── BrokerAuthorization.cs
│       │   └── PeerPermissions.cs
│       ├── Broker/
│       │   ├── Ownership/
│       │   │   ├── OwnerElection.cs
│       │   │   ├── OwnerPolicyInput.cs
│       │   │   ├── OwnerProcess.cs
│       │   │   └── PeerRegistry.cs
│       │   ├── Pipes/
│       │   │   ├── ConnectionBudget.cs
│       │   │   ├── Endpoint.cs
│       │   │   └── PipeListener.cs
│       │   ├── Protocol/
│       │   │   ├── BrokerCommand.cs
│       │   │   ├── BrokerExchange.cs
│       │   │   └── Wire.cs
│       │   ├── AuthorizedMeasurement.cs
│       │   ├── BrokerClient.cs
│       │   ├── BrokerServer.cs
│       │   └── BrokerSession.cs
│       ├── BuiltIns/
│       │   ├── Display/
│       │   │   └── DisplayModule.cs
│       │   └── Grid/
│       │       └── GridModule.cs
│       ├── ConsoleApi/
│       │   ├── Command.cs
│       │   ├── Input.cs
│       │   └── Responses.cs
│       ├── Diagnostics/
│       │   └── IpcDiagnostics.cs
│       ├── Dispatch/
│       │   ├── LocalClient.cs
│       │   └── LocalPublisher.cs
│       ├── Hosting/
│       │   ├── Operations/
│       │   │   └── Measurement.cs
│       │   └── RuntimeFactory.cs
│       ├── AL.Runtime.csproj
│       ├── Program.cs
│       └── README.md
├── Sessions/
│   ├── AL.Session.Client/
│   │   ├── AL.Session.Client.csproj
│   │   ├── HostLauncher.cs
│   │   ├── Lane.cs
│   │   ├── OwnerConnection.cs
│   │   └── SessionClient.cs
│   ├── AL.Session.Contracts/
│   │   ├── Frames/
│   │   │   ├── TerminalFrame.cs  [+]
│   │   │   └── TerminalRun.cs  [+]
│   │   ├── Protocol/
│   │   │   ├── CliLaunchRequest.cs
│   │   │   ├── ExtensionControl.cs
│   │   │   ├── RecoveryFolder.cs
│   │   │   ├── SessionTypes.cs
│   │   │   ├── TerminalDomainsSnapshot.cs
│   │   │   └── TerminalResourceSnapshot.cs
│   │   ├── Providers/
│   │   │   └── ITerminalSession.cs
│   │   └── AL.Session.Contracts.csproj
│   └── AL.Session.Transport/
│       ├── AL.Session.Transport.csproj
│       ├── ImagePins.cs
│       ├── Installation.cs
│       ├── PeerAuthenticator.cs
│       └── Wire.cs
└── Terminal/
    └── AL.Terminal/
        ├── ExtensionWorkers/
        │   ├── ExtensionWorkerNative.cs
        │   ├── ExtensionWorkerPipes.cs
        │   ├── ExtensionWorkerProcess.cs
        │   └── WindowsExtensionTerminalProvider.cs
        ├── Launch/
        │   ├── CommandLaunch.cs
        │   ├── ShellCatalog.cs
        │   └── ShellProcess.cs
        ├── Sessions/
        │   ├── TerminalScreen.cs
        │   ├── TerminalSession.cs
        │   ├── TerminalSession.Resources.cs
        │   └── WindowsTerminalProvider.cs
        ├── Windows/
        │   ├── ConPty/
        │   │   ├── ConsoleBackend.cs
        │   │   ├── ConsoleInputPipe.cs
        │   │   ├── ConsolePipes.cs
        │   │   └── Native.cs
        │   └── Jobs/
        │       └── JobNative.cs
        ├── AL.Terminal.csproj
        ├── packages.aot.lock.json
        └── packages.lock.json
```

## Testy i programy pomocnicze

Unit odzwierciedla podział src. Integration grupuje scenariusze według badanego obszaru. Zachować nazwy projektów i zaktualizować referencje, linkowane źródła oraz listy plików w skryptach.

```text
tests/
├── Integration/
│   ├── Broker/
│   │   ├── broker_continuity.py
│   │   ├── broker_idle.py
│   │   ├── broker_idle_edge.py
│   │   ├── broker_peers.py
│   │   ├── broker_policy.py
│   │   ├── broker_race.py
│   │   ├── broker_series.py
│   │   ├── compare_series.py
│   │   ├── diagnose_ipc.py
│   │   ├── Guest-Broker.ps1
│   │   ├── interrupt.py
│   │   └── runtime_sandbox.py
│   ├── Desktop/
│   │   ├── DesktopDpi/
│   │   │   ├── BudgetNavigationChecks.cs
│   │   │   ├── DesktopDpi.csproj
│   │   │   ├── ModalChecks.cs
│   │   │   ├── PaneFeedbackChecks.cs
│   │   │   ├── Program.cs
│   │   │   ├── ScreenResizeChecks.cs
│   │   │   └── WorkspaceInteractionChecks.cs
│   │   ├── FrameWitness/
│   │   │   ├── build.ps1
│   │   │   ├── Capture.h
│   │   │   └── Main.cpp
│   │   └── WindowRecovery/
│   │       ├── run.py
│   │       └── WindowRecoveryProbe.cs
│   ├── Extensions/
│   │   └── ExternalWorkerFixture/
│   │       ├── ExternalWorkerFixture.csproj
│   │       ├── FixtureBudget.cs
│   │       ├── FixtureJobNative.cs
│   │       ├── manifest.json
│   │       ├── Program.cs
│   │       ├── protocol_smoke.py
│   │       ├── provider.manifest.json
│   │       └── TerminalProviderFixture.cs
│   ├── Sessions/
│   │   ├── AL.SessionProbe/
│   │   │   ├── AL.SessionProbe.csproj
│   │   │   ├── ChannelChecks.cs
│   │   │   ├── OwnershipChecks.cs
│   │   │   ├── Program.cs
│   │   │   └── TerminalChecks.cs
│   │   ├── DomainLoad/
│   │   │   ├── DomainLoad.csproj
│   │   │   ├── Program.cs
│   │   │   └── run.ps1
│   │   ├── IdleControl/
│   │   │   ├── IdleControl.csproj
│   │   │   └── Program.cs
│   │   └── ReapControl/
│   │       ├── Program.cs
│   │       └── ReapControl.csproj
│   └── Terminal/
│       ├── DispatchTrace/
│       │   ├── DispatchTrace.csproj
│       │   └── Program.cs
│       ├── LinuxPty/
│       │   └── probe.py
│       └── TerminalFixture/
│           ├── JobRate.cs
│           ├── Output.cs
│           ├── Program.cs
│           ├── TerminalFixture.csproj
│           └── Workload.cs
├── PublishedAot/
│   ├── cases.py
│   └── verify_runtime.py
└── Unit/
    ├── Apps/
    │   ├── AL.Desktop.Tests/
    │   │   ├── Resources/
    │   │   │   ├── BudgetChecks.cs
    │   │   │   ├── ResourceFormattingChecks.cs
    │   │   │   └── ResourceSampleChecks.cs
    │   │   ├── Sessions/
    │   │   │   ├── HostBrowserChecks.cs
    │   │   │   ├── HostCatalogChecks.cs
    │   │   │   └── RecoveryProfileChecks.cs
    │   │   ├── Terminal/
    │   │   │   ├── TerminalArchiveChecks.cs
    │   │   │   ├── TerminalFolderChecks.cs
    │   │   │   ├── TerminalPaintChecks.cs
    │   │   │   └── TerminalSearchChecks.cs
    │   │   ├── Workspaces/
    │   │   │   ├── ScreenFocusChecks.cs
    │   │   │   ├── WorkspaceContextChecks.cs
    │   │   │   └── WorkspaceLayoutChecks.cs
    │   │   ├── AL.Desktop.Tests.csproj
    │   │   ├── DesktopPreferencesChecks.cs
    │   │   └── Program.cs
    │   └── AL.SessionHost.Tests/
    │       ├── Extensions/
    │       │   ├── ExtensionBackoffChecks.cs
    │       │   ├── ExtensionPlacementChecks.cs
    │       │   ├── ExtensionProviderChecks.cs
    │       │   └── FakeProvider.cs
    │       ├── AL.SessionHost.Tests.csproj
    │       ├── Program.cs
    │       ├── RecoveryFolderChecks.cs
    │       └── ResumeOwnerEvidenceChecks.cs
    ├── Features/
    │   ├── AL.Commands.Parser.Tests/
    │   │   ├── AL.Commands.Parser.Tests.csproj
    │   │   └── Program.cs
    │   ├── AL.Commands.Registry.Tests/
    │   │   ├── AL.Commands.Registry.Tests.csproj
    │   │   ├── DispatcherChecks.cs
    │   │   ├── HistoryChecks.cs
    │   │   └── Program.cs
    │   ├── AL.Discovery.Resume.Tests/
    │   │   ├── AL.Discovery.Resume.Tests.csproj
    │   │   ├── Program.cs
    │   │   └── ResumeReconciliationChecks.cs
    │   ├── AL.Discovery.Tests/
    │   │   ├── AL.Discovery.Tests.csproj
    │   │   └── Program.cs
    │   ├── AL.Extensions.Tests/
    │   │   ├── AL.Extensions.Tests.csproj
    │   │   └── Program.cs
    │   ├── AL.ResourceAdmission.Tests/
    │   │   ├── AL.ResourceAdmission.Tests.csproj
    │   │   └── Program.cs
    │   └── AL.Workspaces.Tests/
    │       ├── AL.Workspaces.Tests.csproj
    │       ├── Program.cs
    │       ├── ResumeSqliteChecks.cs
    │       ├── ScreenLayoutChecks.cs
    │       ├── SqliteFailureChecks.cs
    │       ├── WorkspaceAttachChecks.cs
    │       └── WorkspaceCatalogChecks.cs
    ├── Modules/
    │   ├── AL.Composition.Tests/
    │   │   ├── AL.Composition.Tests.csproj
    │   │   ├── Check.cs
    │   │   ├── GraphTests.cs
    │   │   ├── LifetimeTests.cs
    │   │   ├── Program.cs
    │   │   └── Trace.cs
    │   └── AL.Runtime.Tests/
    │       ├── Authorization/
    │       │   ├── AuthorizationChecks.cs
    │       │   ├── BrokerPolicyChecks.cs
    │       │   └── BrokerPolicyPeer.cs
    │       ├── Broker/
    │       │   ├── BrokerChecks.cs
    │       │   ├── BrokerConnectionFlow.cs
    │       │   ├── BrokerFlow.cs
    │       │   ├── BrokerPressure.cs
    │       │   ├── BrokerProcessChecks.cs
    │       │   ├── BrokerRecovery.cs
    │       │   ├── BudgetModel.cs
    │       │   └── OwnerElectionChecks.cs
    │       ├── Dispatch/
    │       │   ├── ReceiverChecks.cs
    │       │   ├── ReceiverFixture.cs
    │       │   └── WavesDispatch.cs
    │       ├── Exchange/
    │       │   ├── ExchangeBuffer.cs
    │       │   ├── ExchangeRecovery.cs
    │       │   └── ExchangeValidation.cs
    │       ├── AL.Runtime.Tests.csproj
    │       └── Program.cs
    ├── Sessions/
    │   └── AL.Session.Client.Tests/
    │       ├── AL.Session.Client.Tests.csproj
    │       └── Program.cs
    └── Terminal/
        └── AL.Terminal.Tests/
            ├── AL.Terminal.Tests.csproj
            ├── ColorRoleChecks.cs
            ├── ExtensionPressureChecks.cs
            ├── GenericCliChecks.cs
            ├── Program.cs
            └── RetentionChecks.cs
```

## Budowanie, publikacja i pomiary

R02 zachowuje wejścia publish.py, session_runtime.py i verify.py. Release/projects.json ma opisywać ścieżki i wpływ projektów na zgodność hosta. Przed przenosinami zaktualizować importy, wywołania, wykrywanie korzenia repo i testy klucza hosta. SoftwareGraph pozostaje osobnym submodułem.

```text
tools/
├── aot-offline/
│   ├── Guest.ps1
│   ├── Invoke-Sandbox.ps1
│   ├── replay.py
│   ├── Test-Standalone.ps1
│   └── Watch-Input.ps1
├── CodeGraphCheck/
│   ├── tests/
│   │   ├── driver.py
│   │   ├── FrameTests.cs
│   │   └── FrameTests.csproj
│   ├── bindings.py
│   ├── check.py
│   ├── cli.py
│   ├── contract.py
│   ├── suggestion.py
│   └── verify.py
├── r00/
│   ├── audit.py
│   ├── combined.py
│   ├── observations.py
│   ├── publication.py
│   ├── replay.py
│   ├── test_archive.py
│   ├── test_validation.py
│   └── validation.py
├── r01/
│   ├── audit.py
│   ├── prepare_receiver_baseline.py
│   ├── test_audit.py
│   ├── test_it10b.py
│   ├── verify.ps1
│   ├── verify_it10b.py
│   ├── verify_policy.py
│   ├── verify_receiver.py
│   └── verify_recovery.py
├── r02/
│   ├── Installation/
│   │   ├── check_host_switch.ps1
│   │   ├── hosts.ps1
│   │   └── runtime_probe.py
│   ├── Measurements/
│   │   ├── admission.py
│   │   ├── capacity.py
│   │   ├── measure.py
│   │   ├── metrics.py
│   │   ├── summarize.py
│   │   └── timing.py
│   ├── Probes/
│   │   ├── compositor.py
│   │   ├── desktop.py
│   │   ├── dispatch.py
│   │   ├── echo.py
│   │   ├── echo_blocks.py
│   │   ├── gpu.py
│   │   ├── idle.py
│   │   ├── idle_race.py
│   │   ├── launch.py
│   │   ├── lifecycle.py
│   │   ├── probe.py
│   │   ├── quiet.py
│   │   ├── reap_experiment.py
│   │   ├── reap_pair.py
│   │   ├── startup.py
│   │   └── two_windows.py
│   ├── Release/
│   │   ├── current_release.py
│   │   ├── projects.json  [+]
│   │   └── repeat_build.py
│   ├── Sandbox/
│   │   ├── Guest.ps1
│   │   ├── isolation.py
│   │   └── sandbox.py
│   ├── Tests/
│   │   ├── test_detach_review.py
│   │   ├── test_replay.py
│   │   ├── test_session_runtime.py
│   │   └── test_verify_sessions.py
│   ├── Validation/
│   │   ├── check_scope.py
│   │   ├── regression.py
│   │   ├── verify_endurance.py
│   │   ├── verify_lifetime.py
│   │   ├── verify_metrics.py
│   │   ├── verify_publication.py
│   │   ├── verify_recovery.py
│   │   └── verify_sessions.py
│   ├── publish.py
│   ├── README.md
│   ├── session_runtime.py
│   └── verify.py
└── SoftwareGraph/  [submoduł]
```

## Dokumentacja i historia

Zachować ścieżki iteracji, dowodów i przekazań. Pliki tej propozycji znajdują się w plans.

```text
docs/
├── adr/
│   ├── CG07.md
│   ├── GOV03.md
│   ├── R00.md
│   ├── R01.md
│   └── R02.md
├── evidence/
│   ├── AVALONIA-G1/  [63]
│   ├── AVALONIA-G2/  [8]
│   ├── AVALONIA-G2V/  [81]
│   ├── AVALONIA-SESSIONS/  [202]
│   ├── IT-0001/  [29]
│   ├── IT-0002/  [17]
│   ├── IT-0003/  [56]
│   ├── IT-0004/  [12]
│   ├── IT-0005/  [34]
│   ├── IT-0006/  [19]
│   ├── IT-0007/  [38]
│   ├── IT-0008/  [145]
│   ├── IT-0008B/  [222]
│   ├── IT-0008C/  [207]
│   ├── IT-0009/  [33]
│   ├── IT-0010/  [120]
│   ├── IT-0010B/  [247]
│   ├── IT-0011/  [1356]
│   ├── IT-0011B/  [24]
│   ├── IT-0011C/  [10]
│   ├── IT-0011D/  [7]
│   ├── IT-0012/  [6]
│   ├── IT-0012B/  [2]
│   ├── IT-0012C/  [2]
│   ├── IT-0013/  [17]
│   ├── IT-0014/  [28]
│   ├── IT-0015/  [24]
│   ├── IT-0016/  [29]
│   └── IT-0017/  [204]
├── handoffs/  [48]
├── mockups/  [76]
├── plans/
│   ├── AVALONIA-G2.md
│   ├── AVALONIA-G2V-V4-V7.md
│   ├── AVALONIA-G2V.md
│   ├── AVALONIA-MOCKUP-FLOW.md
│   ├── AVALONIA-SESSIONS-S0-S4.md
│   ├── AVALONIA-SESSIONS.md
│   ├── IT-0010B-IT-0011.html
│   ├── IT-0010B-IT-0011.md
│   ├── IT-0011B-IT-0015.md
│   ├── IT-0011B.brief.md
│   ├── IT-0011B.scope.json
│   ├── IT-0011C-IT-0024.md
│   ├── IT-0012-capabilities.json
│   ├── IT-0012-R1.md
│   ├── IT-0015-P1.md
│   ├── IT-0017-R07.md
│   ├── REPO-STRUCTURE-REVIEW.md
│   ├── REPO-TREE-FULL.txt  [+]
│   ├── REPO-TREE-MAP.csv  [+]
│   ├── REPO-TREE.md  [+]
│   ├── RESOURCE-MANAGER.md
│   └── SESSION-CONTINUITY.md
├── ROADMAP.md
├── SOFTWAREGRAPH.md
└── VALIDATION.md
```

## Prototypy

Zachować ścieżki wejściowe prób i powiązania między projektami. Pełna lista plików znajduje się w TXT.

```text
spikes/
├── AL.AotProbe/  [7]
├── AL.BindingProbe/  [8]
├── AL.CombinedCommitProbe/  [12]
├── AL.CommitProbe/  [4]
├── AL.DetachProbe/  [15]
├── AL.GroupCommitProbe/  [10]
├── AL.IdentityProbe/  [2]
├── AL.IpcProbe/  [10]
├── AL.JobEventsProbe/  [10]
├── AL.LiveIpcProbe/  [16]
├── AL.PackedIpcProbe/  [3]
├── AL.PidHistory/  [7]
├── AL.PtyProbe/  [25]
├── AL.ReserveProbe/  [8]
├── AL.StdinProbe/  [2]
├── AL.StreamProbe/  [10]
├── AL.StreamProfile/  [4]
├── AL.VtCases/  [8]
├── AL.VtPadding/  [4]
└── AL.VtProbe/  [6]
```

## Granice inwentaryzacji

Uwzględniono śledzone pliki i lokalne dodatki w katalogach produktu, testów, narzędzi, dokumentacji i prób oraz pliki główne repozytorium. Pominięto lokalne wyniki .artifacts-*, katalogi generowane, metadane Git i CodeGraph oraz drugą kopię AL/. Submoduł występuje jako pojedynczy wpis. Archiwa zachowują oryginalną treść i nazwy.
