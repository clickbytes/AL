# Przegląd projektu AL · 20.12.2026

Przekazanie dla kolejnego agenta. Obejmuje stan repozytorium, build i testy, niezacommitowane zmiany, architekturę oraz UX/UI AL Desktop. Uzupełnia [roadmapę](../ROADMAP.md), [plan codziennego terminala](TERMINAL-DAILY.md), [karty L1–L5](TERMINAL-DAILY-LUNA.md) i [informację o trwających operacjach](DESKTOP-BUSY-FEEDBACK.md). Nie zastępuje ich kryteriów odbioru.

## 0. Zakres i metoda

| Część | Wykonawca | Źródła | Niezależność |
|---|---|---|---|
| Build, testy, przegląd zmian roboczych | Worker A | `AL.slnx`, 13 programów `*.Tests`, DesktopDpi, `tools/r02`, `git diff` | Osobna sesja agenta, bez edycji repozytorium |
| Architektura i kod | Worker B | CodeGraph, csproj, wcześniejsze przeglądy `REPO-*` | Osobna sesja agenta, tylko odczyt |
| UX/UI, higiena repozytorium, integracja | Prowadzący | Zrzuty z `artifacts/` i `docs/evidence/` (19–20.12), kod widoków Desktop, README | Prowadzący zlecał też pozostałe części, więc niezależność jest ograniczona |

Zrzuty pochodzą z 19.12, godz. 20:31 (`artifacts/AVALONIA-Manager-modal04-tests/`), oraz z 20.12 (`artifacts/palette-ui`, `artifacts/al-home-ui`, `docs/evidence/AVALONIA-SESSIONS/DailyTerminal`). Nie obejmują bieżących zmian roboczych w pasku tytułu i stanie przycisków. Każde ustalenie z obrazu potwierdzono w kodzie, jeśli podano ścieżkę i wiersz.

## 1. Najważniejsze wnioski

1. **Fundament działa i jest dobrze udokumentowany.** R00–R02 przyjęte, ostatnia iteracja zgłasza 14/14 programów testowych, 8/8 prób Native AOT i 48/48 testów narzędzi ([raport](../evidence/AVALONIA-SESSIONS/DailyTerminal/results.md)). Bieżące drzewo robocze z niezacommitowanymi zmianami daje managed Release bez ostrzeżeń, 14/14 i 48/48 (§3). Native AOT w tym przeglądzie nie uruchomiono.
2. **Zmiany robocze nie są gotowe do commita.** Po Refresh można drugi raz uruchomić Desktop dla tego samego hosta, nazwa dostępna New screen traci skrót, a widok powiela logikę presentera (§4).
3. **Klient sesji może utknąć po zamknięciu kanału sterowania**, bo wyjątek zamkniętego kanału jest traktowany jak zwykły komunikat. Desktop nie ma też globalnej obsługi wyjątków (A-01, A-03).
4. **Największe ryzyko UX to wejście do niewłaściwego panelu.** Fokus panelu głównego nie ma obrysu, a dwa panele o tej samej nazwie rozróżnia tylko PID w stopce (UX-01).
5. **Model pojęć jest niespójny.** „Session” oznacza zarówno grupę ekranów, jak i terminal na hoście. Funkcje sesji mają około dziesięciu nakładających się punktów wejścia (UX-02, UX-03).
6. **Język wizualny jest wdrożony częściowo.** Dialogi są zaokrąglonymi kartami, listy biorą niebieski akcent Windows, a wspólny styl przycisków obejmuje mniejszość przycisków (UX-05 do UX-08). W widocznym tekście są uszkodzone znaki (A-06).
7. **Domyślne limity utrudniają codzienną pracę.** Terminal ma 5% CPU hosta, 16 procesów i 1 GiB. Suwak pozwala tylko obniżyć limit. Decyzję podejmuje użytkownik (UX-16).
8. **Kończy się miejsce na dysku.** `artifacts/` zajmuje 192,8 GB, a na E: zostało 20,7 GB. Według nowej reguły maszyny build ma trafiać do `F:\Build`, a `run.ps1` ma katalog na stałe w repozytorium (H-02, H-03).
9. **`TerminalWindow` jest jedną klasą w 41 plikach** (około 5650 wierszy). To główny koszt zmian w Desktop (§5). Warstwy projektów są poza tym zdrowe: brak cykli, a SQLite występuje tylko w warstwie trwałości.

## 2. Stan roboczy i higiena repozytorium

Gałąź `main`, HEAD `63455c4`. Niezacommitowane: 19 zmienionych plików (+404/−173) oraz nowe `src/Apps/AL.Desktop/Shell/Feedback/` i `Shell/ScreenOptionsMenu.cs`. Dotyczą [DESKTOP-BUSY-FEEDBACK](DESKTOP-BUSY-FEEDBACK.md). Ich przegląd jest w §4.

| ID | Ustalenie | Dowód | Działanie |
|---|---|---|---|
| H-01 | Zagnieżdżony klon `AL/` z własnym `.git` (origin GitHub, 19.12, 07:56), 3486 plików, 27,5 MB, nieśledzony. CodeGraph go indeksuje, więc zapytania zwracają zdublowane symbole, np. `AL/src/AL.Session.Contracts/ITerminalSession.cs` | `git status`, wyniki `codegraph_explore` | Decyzja użytkownika: usunąć lub przenieść poza repozytorium, potem `codegraph sync`. Do tego czasu pomijać `AL/` w zapytaniach i przydziałach, jak w regułach LUNA |
| H-02 | `artifacts/` ma 319 katalogów i 192,8 GB, większość około 2,1 GB. Na E: zostało 20,7 GB. `run.ps1` wymaga 3 GiB na publikację. W katalogu głównym jest 11 katalogów `.artifacts-*` (około 375 MB), ignorowanych tylko przez reguły `bin/` i `obj/` | `Get-PSDrive E`, pomiar katalogów | Polityka retencji w narzędziach: zostawić oznaczone wydania, `session-runtime` z żywymi hostami i ostatnie N prób. Sprzątanie tylko za zgodą użytkownika, bo README zabrania usuwania artefaktów z działającym hostem. **Stan 20.12:** przyczyny narastania usunięte w kodzie (pliki pośrednie, retencja, wyciek `AL-WR-*`), istniejące dane czekają na zgodę, zob. [DISK-HYGIENE-01](../evidence/DISK-HYGIENE-01/results.md) |
| H-03 | Nowa reguła tej maszyny: wynik każdego buildu w `F:\Build\<projekt>\<checkout-lub-zadanie>\<toolchain>`, a `TEMP`/`TMP` procesu buildu na F:. `run.ps1:22` ma na stałe `artifacts` w repozytorium, a `run.ps1:41` odrzuca host spoza tego katalogu | `run.ps1` | Ręczny build: `dotnet build --artifacts-path F:\Build\AL\...` i `publish.py F:\Build\AL\...\native`. Konfigurowalny katalog dla `run.ps1` wymaga projektu, bo położenie jest częścią modelu zaufania (README: chroniony katalog) |
| H-04 | Pusty pozostały katalog `src/AL.Terminal/obj` po przeniesieniu projektu do `src/Terminal/AL.Terminal` | `Get-ChildItem` | Usunąć |
| H-05 | Każde polecenie git wypisuje `unable to find all commit-graph files` | wyjście git | `git commit-graph write --reachable` lub zignorować. Ostrzeżenie nie wpływa na wyniki |

## 3. Build i testy bieżącego drzewa

Drzewo robocze z 20.12, HEAD `63455c4` ze zmianami z §2. Managed Release. Wynik i `TEMP`/`TMP` na `F:\Build\AL\review-20261220`.

~~~powershell
$core = "$env:LOCALAPPDATA\Temp\AL-VTAlt0003\pkg\lib\net10.0\Devolutions.Terminal.Core.dll"  # przed zmianą TEMP
$root = 'F:\Build\AL\<zadanie>'
New-Item -ItemType Directory -Force "$root\tmp" | Out-Null
$env:TEMP = "$root\tmp"; $env:TMP = $env:TEMP
rtk proxy dotnet build AL.slnx -c Release --artifacts-path "$root\dotnet\Release" `
  "-p:CorePath=$core" "-p:ModuleAppsRoot=E:\Git\AL\artifacts\dsModuleApps" -nodeReuse:false -p:UseSharedCompilation=false
~~~

| Próba | Wynik |
|---|---|
| `git -c core.whitespace=cr-at-eol diff --check` | Bez uwag |
| Build `AL.slnx` Release | PASS, 0 ostrzeżeń, 0 błędów. SHA-256 Core zgodny z przypięciem w `tools/r02/publish.py`, ModuleApps na `287c6d8d` |
| 13 programów `*.Tests` | PASS 13/13, kod 0. AL.Desktop.Tests obejmuje nowe próby listy hostów |
| DesktopDpi | PASS. Osiem motywów, skala 1; 1,25; 1,5; 2 |
| `python -B -m unittest discover -s tools/r02` | PASS 48/48 |
| `node --test docs/mockups/tests/regression.cjs` | PASS 6/6 |
| Debug, `publish.py` i `regression.py` Native AOT, WindowRecovery | NOT RUN w tym przeglądzie |

Logi są w `F:\Build\AL\review-20261220\logs\`, a 32 zrzuty palety z DesktopDpi (`AL_PALETTE_EVIDENCE`) w `F:\Build\AL\review-20261220\screens\`. Zrzuty nie pokazują stanów zajętości.

Obserwacje środowiska: pierwsza próba buildu na C: przerwała się z MSB3027/MSB3021 z powodu braku miejsca na dysku. W buildzie Release projekt ModuleApps `Abstractions` spoza rozwiązania kompiluje się w Debug, bo MSBuild nie przekazuje konfiguracji do takiej referencji. Zachowanie sprzed tych zmian.

## 4. Przegląd niezacommitowanych zmian

Zakres to stan zajętości przycisków według [DESKTOP-BUSY-FEEDBACK](DESKTOP-BUSY-FEEDBACK.md). Ustalenia 1 i 5 prowadzący potwierdził w kodzie.

| # | Rodzaj | Ustalenie | Miejsce | Działanie |
|---|---|---|---|---|
| 1 | Ryzyko, potwierdzone w kodzie | Udany Refresh czyści `LaunchRequested`. Scenariusz: Open host, potem Refresh, potem ponownie Open host na tym samym wierszu uruchamia drugi Desktop dla tego samego hosta. `run.ps1 -ReconnectHost -Detach` tego nie wykrywa | `Sessions/Hosts/HostListPresenter.cs:77-78`, `run.ps1:51` | Zachować zbiór żądań dla tożsamości nadal obecnych na liście. Test dla sekwencji Open, Refresh, Open |
| 2 | Ryzyko | Widok ponownie wylicza etykietę i dostępność przycisku, które liczy już `HostListState.Rows`. Przy `FailedTarget` presenter daje „Refresh before retry”, a widok „Unavailable”. Po przebudowie wierszy etykieta się zmienia. `ShowManagerAsync` ma około 140 wierszy funkcji lokalnych | `Sessions/Hosts/TerminalWindow.Manager.cs:92-107`, `HostListPresenter.cs:16-30` | Widok renderuje wyłącznie `Rows()`, bez własnej logiki (SRP) |
| 3 | Potwierdzone, drobne | `Stale` i `HasRows` są liczone, ale widok ich nie czyta. Po nieudanym odświeżeniu wiersze wyglądają na aktualne, a Open pozostaje aktywny | `HostListPresenter.cs:11`, `:14` | Oznaczenie nieaktualnych wierszy zgodnie z planem („Showing last results”) |
| 4 | Potwierdzone, drobne | Notatka pod wierszem pokazuje `state.Message`. Kolejny nieudany Refresh zastępuje błąd uruchomienia komunikatem o odświeżeniu | `TerminalWindow.Manager.cs:105` | Osobny komunikat wiersza i sekcji |
| 5 | Regresja dostępności, potwierdzona | `SetLabel(add, "New screen", …)` przy każdym odświeżeniu nadpisuje nazwę dostępną „New screen · Ctrl+Shift+T”, więc skrót znika z nazwy. Podpowiedź go zachowuje | `Shell/TerminalWindow.Layout.cs:116`, `Shell/Feedback/OperationButtonState.cs:14`, `Shell/TerminalWindow.Chrome.cs:26` | `SetLabel` przyjmuje osobną nazwę dostępną albo zachowuje dotychczasową w stanie bezczynności |
| 6 | Kosmetyczne | Polecenia Observe mają `Target`, więc „PowerShell · 1234” pojawia się dwa razy w wierszu palety | `Workspaces/Screens/TerminalWindow.Screens.cs:126`, `Commands/CommandPalette.cs:97` | Usunąć duplikat z tytułu lub celu |
| 7 | Prawdopodobne | Etykieta zajętości dostaje szerokość etykiety bezczynnej i wielokropek. „Earlier” → „Searching…” oraz „Saved layouts” → „Loading layouts…” będą ucięte. Nazwa dostępna jest pełna | `Shell/Feedback/OperationButtonState.Scope.cs:24-25`, `Terminal/Search/TerminalSearchPanel.cs:57` | Minimalna szerokość według dłuższej etykiety albo krótsze teksty. Zrzut DesktopDpi |
| 8 | Drobiazg (SRP testu) | `HostListPresenterChecks.ReloadAndOpenAsync` to jeden scenariusz z około 13 asercjami zależnymi od licznika `loads` | `tests/Unit/Apps/AL.Desktop.Tests/HostListPresenterChecks.cs` | Podzielić na niezależne przypadki |

Sprawdzone bez uwag: zwalnianie zajętości po błędzie w `OpenAsync` i `ReloadAsync`, blokada ponownego wejścia (`openingScreen`, `LaunchBlocker`, `Earlier`), odrzucanie wyników po zamknięciu dialogu (`disposed`, ID operacji, `Changed = null`), rozpoznawanie ponownie użytego PID przez `HostIdentity` z czasem startu, a także dostępność pozycji usuniętych z menu New screen z palety.

Plan mówi, że 14/14 programów przechodzi, i to się powtórzyło. Plan zapowiada też próby DesktopDpi dla przypisania stanu do przycisku, stałej szerokości, zmiany motywu w trakcie pracy, dłuższych etykiet i nazw dostępnych. Tych prób nie ma, a dodano tylko kontrolę, że przyciski New screen nie zmieniają położenia. Próg 150 ms, komunikat „Still…” po około 3 s i ograniczenie animacji są odłożone na kolejny etap (wiersz 21 planu).

## 5. Architektura i kod

Ścieżki zaczynające się od `src/` są względem katalogu repozytorium, pozostałe względem `src/Apps/AL.Desktop/`. Krótkie nazwy plików można znaleźć przez `codegraph_explore`. Prowadzący potwierdził w kodzie ustalenia A-01 (klasyfikacja wyjątków), A-03, A-04 (limit 12) i A-06. Pozostałe opierają się na odczycie Worker B. „Prawdopodobne” oznacza brak odtworzenia na żywym hoście.

**Uwaga do CodeGraph.** Około połowy trafień `codegraph_explore` pochodzi z zagnieżdżonego `AL/` (H-01). Niektóre krawędzie wywołań przechodzą między drzewami, np. `callers TakeAsync` łączy `src/Apps/AL.Desktop/Sessions/SessionControl.cs:12` z `AL/src/AL.Desktop/Connection.cs:19`. Każde wskazanie spoza `src/`, `tests/` i `tools/` trzeba odrzucić.

| ID | Waga | Ustalenie | Miejsce | Działanie | Pewność |
|---|---|---|---|---|---|
| A-01 | Wysoka | Martwy kanał sterowania nie prowadzi do ponownego połączenia. `Lane.CallAsync` zamyka strumień przy każdym błędzie i zamienia błąd hosta na `InvalidOperationException`. `SessionController.RunAsync` traktuje każdy `InvalidOperationException` jako komunikat, a `ObjectDisposedException` jest jego podklasą. `SessionResourceAccess.RunAsync` i `RunExtensionAsync` przekazują błędy IO i timeout do UI bez `LostAsync`. Scenariusz: timeout odczytu zasobów zamyka kanał. Obraz dalej się odświeża, a wpisywanie i lista co 600 ms dają tylko komunikaty o zamkniętym potoku | `src/Sessions/AL.Session.Client/Lane.cs:45-52`, `src/Apps/AL.Desktop/Sessions/SessionController.cs:320-323`, `:175-187`, `SessionResourceAccess` `:94-115` | Typowany wyjątek protokołu z kodem błędu, osobny wyjątek zamkniętego kanału i jeden klasyfikator dla trzech użytkowników bramki `operations`. Test z wstrzykniętym błędem w `ReadResourcesAsync` | Klasyfikacja potwierdzona, zawieszenie prawdopodobne |
| A-02 | Średnio-wysoka | Kody błędów protokołu to luźne napisy: pięć kodów w 31 miejscach w 13 plikach, bez definicji w `AL.Session.Contracts` | m.in. `OwnedSession.cs`, `WriterLease.cs`, `SessionFailure.cs`, `SessionOutputFollower.cs:41`, `ExtensionHostService.cs:132-136`, `CpuBudgetChange.cs` | `SessionErrorCodes` w Contracts. Test, że każdy kod hosta ma opis w `SessionFailure` | Potwierdzone |
| A-03 | Średnia | Desktop nie ma globalnej obsługi wyjątków: 95 handlerów `+= async`, 5 metod `async void` i brak `UnhandledException` oraz `UnobservedTaskException`. Wyjątek spoza oczekiwanych typów zamyka Desktop. Powłoki przetrwają w hoście, ale niezapisany układ ginie. Przykład: `WorkspaceCatalogView.RunAsync` łapie tylko `IsReadFailure` | `Commands/TerminalWindow.Commands.cs:182`, `Terminal/TerminalResizeController.cs:43`, `Workspaces/Panes/PaneWorkspaceWindow.cs:253`, `Sessions/Launch/TerminalWindow.Discovery.cs:74`, `Workspaces/Snapshots/WorkspaceSnapshotDialog.cs:54` (Desktop) | Wspólny wrapper poleceń UI z raportem w pasku stanu i globalny handler z próbą zapisu migawki | Potwierdzone, ścieżka awarii nie wywołana |
| A-04 | Średnia | Każdy panel otwiera własne połączenie klienta: `SessionController` z 2 potokami i odpytywaniem listy co 600 ms. Host ma na sztywno 12 par nasłuchu. Współdzielą je okno główne, katalog sesji, klient rozszerzeń i krótkotrwałe połączenia. 13. klient kończy się po 10 s komunikatem „operation canceled”. Każde połączenie liczy SHA-256 obrazu peera po obu stronach | `Workspaces/Panes/WorkspacePaneView.cs:73,84`, `src/Apps/AL.SessionHost/**/Listeners.cs:13`, `OwnerConnection.cs:10`, `ImagePins.cs:50-55` | Jedno połączenie na okno lub proces albo nazwany limit z czytelnym błędem. Pomiar z 4 panelami i 3 oknami | Limit potwierdzony, wyczerpanie prawdopodobne |
| A-05 | Średnia | Zapis wejścia na hoście trzyma blokadę sesji do 3 s. Przy zatorze ConPTY stoją odczyty obserwatorów, przejęcie, odłączenie i sprzątanie | `src/Apps/AL.SessionHost/Sessions/OwnedSession.cs:163-173` (blokada od `:134`) | Osobna blokada wejścia, bo `TerminalSession` ma już `inputGate`. Zachować kontrolę epoki | Prawdopodobne |
| A-06 | Średnia | Uszkodzone znaki w widocznym tekście: „Active  Â·  …” i „Synchronizingâ€¦”. Błąd jest już w HEAD | `src/Apps/AL.Desktop/Shell/TerminalWindow.cs:108`, `:112` | Poprawić. Dodać kontrolę `Â\|â€` do `diff --check` lub testu | Potwierdzone |
| A-07 | Średnia | Stan widoków jest sprzątany ręcznie w kilku miejscach. `paneNames`, `screenNames`, `screenOrigins` i `restoredPaneBindings` w trzech blokach, `fontSizes` tylko w jednym, `splitViews` tylko po błędzie, a `lastFolders` nigdy | `Workspaces/Panes/TerminalWindow.Panes.cs:368-369`, `:386-393`, `Workspaces/Screens/TerminalWindow.ScreenMoves.cs:141-146`, `Shell/TerminalWindow.Layout.cs:128`, `Commands/TerminalWindow.Alc.cs:245`, `TerminalWindow.Folders.cs:9` (Desktop) | Jeden rejestr stanu widoku z metodą `Forget(viewId)` | Potwierdzone |
| A-08 | Średnia | Sondy w produkcyjnym EXE: 25 plików i 5181 wierszy, 22% kodu Desktop. Włącza je wyłącznie przełącznik CLI. Większość wymaga paczki lab, ale kontrola jest skopiowana około 9 razy. `--probe` nie ma tej kontroli i uruchamia prawdziwe powłoki na losowej instancji. Każda refaktoryzacja `TerminalWindow` wymaga zmian w `PreviewProbe` | `src/Apps/AL.Desktop/Program.cs:18-52`, `Diagnostics/**`, `LifecycleProbe.cs:60-62` | Wspólne `LabBundle.Require()` i router sond. Wyłączenie z buildu wymaga decyzji właściciela, bo wcześniejszy przegląd zakładał porównywalne pomiary na tym samym EXE | Potwierdzone |
| A-09 | Niska-średnia | UI zna technologię magazynu: siedem kopii `e is DbException or IOException…` | `BudgetWindow.cs:394`, `CpuBudgetApplication.cs:100`, `RecoverySettings.cs:13`, `WorkspaceCatalogView.cs:265`, `LayoutsView.cs:370`, `Snapshots.cs:325`, `WorkspaceSnapshotDialog.cs:189` | `WorkspaceStorageException` z AL.Workspaces | Potwierdzone |
| A-10 | Niska-średnia | Ta sama akcja ma różne warunki wstępne. Paleta sprawdza dostępność i aktualność celu, a menu kart i kontekstowe wywołują `CloseViewAsync` bezpośrednio, z pominięciem kontroli otwartego dialogu, zamykania i nieaktualnego celu | `Commands/TerminalWindow.Commands.cs:244`, `:270-279`, `Sessions/TerminalWindow.SessionTabs.cs:87,134,230` | Jeden router poleceń dla palety, menu i skrótów. Wklejanie jest już wspólne (`TerminalPaste.RunAsync`) | Potwierdzone |
| A-11 | Niska | Warstwy są zdrowe: brak cykli, Contracts bez implementacji, SQLite tylko w `Persistence/Sqlite`. Planery bez UI (`CpuBudgetPlanner`, `BudgetDraft`, `SessionCpuLimit`, `WindowRestorePlanner`, `WorkspaceRestoreCoordinator`) leżą jednak w EXE Avalonia. `PeerAuthenticator.cs:45` dopuszcza nazwy obrazów testowych w produkcji. Jest to bezpieczne tylko dlatego, że wydanie przypina host i GUI (`publish.py:169,196`) | jak obok | Przenieść planery do bibliotek Features. Rozdzielić listy obrazów lab i produkcji | Potwierdzone |
| A-12 | Niska | Higiena buildu. Testy nie dziedziczą `src/Directory.Build.props` (ostrzeżenia jako błędy) ani centralnych wersji pakietów. `DesktopDpi.csproj:10` przypina wersję w wierszu. Wersje pakietów powtarzają się w `AL.Desktop.csproj:24-46` i `publish.py:116-122`. Liczby bez nazwy: `Listeners.cs:13`, `OwnerLifetime.cs:38`, `TerminalArchiveMaintenance.cs:23` (499), `SessionRoutes.cs:34` (15) | jak obok | `Directory.Build.props` dla `tests/`, jedno źródło wersji i nazwane stałe przy właścicielach | Potwierdzone |

### `TerminalWindow` · propozycja podziału

Jedna klasa w 41 plikach, około 5650 wierszy. W [przeglądzie struktury](REPO-STRUCTURE-REVIEW.md) plików było 35, więc problem narasta. Współdzielony stan obejmuje `controller`, `navigation`, `paneState`, `screens`/`screenViews`, `tools`, około 11 słowników z kluczem Guid i około 10 flag trybu (`closing`, `splitting`, `restoringMainSnapshot`, `importingScreen`, `openingWorkspace`, `openingScreen`, `recoveringScreen`, `overviewActionPending`, `confirmingDetach`). `Refresh()` (`Shell/TerminalWindow.cs:93-124`) przy każdym `Changed` wywołuje około 10 części. Panel główny jest osobnym przypadkiem obok `WorkspacePaneView` (UX-01), a `PaneWorkspaceWindow` to trzecia ścieżka paneli (UX-04). Gotowe punkty podziału: WindowNavigationState, WindowPaneState, WindowSnapshotWriter, ResourcePresenter, TabCpuSampler, HostListPresenter, PaletteState, ThemeSelection, SettingsPresenter i DiscoveryController.

Kolejność od najmniejszego ryzyka:

1. Rejestr stanu widoku z metodą `Forget(viewId)` (A-07).
2. Flagi trybu zastąpione jednym obiektem stanu operacji (enum i `TryBegin`).
3. Kontroler zasobów: Resources, TabCpu, Budgets, Domains.
4. Koordynator uruchamiania: Discovery, Profiles, Folders z zegarem 2 s.
5. Kontroler trwałości: Snapshots, Catalog, Startup (etap 3 wcześniejszego przeglądu).
6. Jeden router poleceń dla palety, menu i skrótów (A-10).
7. Na końcu Panes, Screens i ScreenMoves, łącznie z ujednoliceniem panelu głównego.

Ryzyka: przynależność do wątku UI, kolejność efektów ubocznych `Refresh` (resize, writer), sondy sięgające do pól wewnętrznych (`PreviewProbe`, DesktopDpi) i utrata semantyki blokad przy łączeniu flag. Każdy krok jako osobny PR z pełnym 14/14 i co najmniej `preview`, `workspace-probe` oraz `snapshot-probe` na Native AOT.

### Luki w testach

- CodeGraph nie znajduje testów w promieniu trzech wywołań od `SessionController.WriteAsync`, `CommandAsync`, `SessionOutputFollower`, `SessionConnection`, `SessionFailure`, `PeerAuthenticator`, `OwnedSession.LeaveAsync`/`AcquireAsync` i `ExtensionHostService`.
- Brak wstrzykiwania błędów dla zamknięcia kanału, utraty połączenia i timeoutu zapisu pod blokadą sesji (A-01, A-05).
- Zachowanie `TerminalWindow` sprawdzają tylko sondy w produkcyjnym EXE i DesktopDpi.
- Harness jest kruchy: każdą próbę rejestruje się ręcznie w `Program.cs`, pierwszy błąd przerywa przebieg, miesza się `await` z `.GetAwaiter().GetResult()`. Nie ma zbiorczego skryptu ani CI (brak `.github`).
- Pragmatycznie: zostawić konsolowe EXE, bo pasują do AOT. Dodać mały wspólny harness (nazwane próby, kontynuacja po błędzie, podsumowanie i kod wyjścia) oraz `tools/test.ps1` z budowaniem na `F:\Build`. Testy jednostkowe nie wymagają AOT, więc xUnit v3 lub MSTest na Microsoft.Testing.Platform też wchodzą w grę.

### Wcześniejsze przeglądy

- **Zamknięte:** zbędna referencja Runtime→Resources, wydzielony `AL.Modules.Core` (z `InternalsVisibleTo` dla 4 zestawów), grupowanie projektów, podział Session.Contracts na Protocol, Frames, Providers i Control, usunięte linki `Compile Include` dla `TerminalTheme` i Composition, katalog projektów `tools/r02/Release/projects.py` oraz wspólne wklejanie.
- **Otwarte:** podział `TerminalWindow` (35 → 41 plików), link `JobNative.cs` w `ExternalWorkerFixture.csproj:21` i trzy linkowane pliki DispatchTrace, decyzja o sondach w produkcyjnym EXE.

## 6. UX/UI AL Desktop

Ścieżki bez prefiksu są względem `src/Apps/AL.Desktop/`. Priorytet **P1** oznacza ryzyko wejścia do niewłaściwego procesu lub utraty pracy. **P2** oznacza spójność i zrozumiałość, a **P3** szlif.

### Co działa dobrze

- Role wejścia są nazwane słowami („In control”, „Observer”, „Synchronizing…”, „Exited”) i nie polegają wyłącznie na kolorze (`Workspaces/Panes/PaneHeader.cs:158`).
- Paleta pokazuje niedostępne pozycje z powodem blokady i celem. Ma kategorie oraz skróty, a dla `close` preferuje odłączenie zamiast zakończenia procesu (`Commands/PaletteState.cs:59`).
- Pasek stanu mówi, dokąd trafia klawiatura („Keys go to …”).
- Dialogi destrukcyjne otwierają się z fokusem na Cancel, a Escape przywraca poprzedni fokus.
- Polskie znaki, osiem motywów z policzonym kontrastem i nazwy automatyzacji w wielu kontrolkach (83 wywołania `AutomationProperties` w 30 plikach poza `Diagnostics/`). Pełnego pokrycia czytnikiem ekranu nie sprawdzono.

### Ustalenia

| ID | P | Problem | Dowód | Proponowane działanie |
|---|---|---|---|---|
| UX-01 | P1 | Sygnał fokusu zależy od rodzaju panelu. Panel główny (`primaryPaneContent`) nie ma obrysu, a dodatkowe panele dostają Accent. Aktywny nagłówek różni się tylko 8% domieszką tekstu do tła. Dwa panele „PowerShell 7” rozróżnia tylko PID w stopce. TERMINAL-DAILY §11 uznaje wysłanie tekstu do innego procesu za bloker | `Workspaces/Panes/TerminalWindow.Panes.cs:22`, `WorkspacePaneView.cs:126`, `PaneHeader.cs:133-136`, zrzut `report.split.png` | Jeden obrys fokusu dla wszystkich paneli, o kontraście co najmniej 3:1 wobec tła. Unikalne nazwy domyślne („PowerShell 7 · 2”). Test DesktopDpi dla panelu głównego i dodatkowego w ośmiu motywach |
| UX-02 | P1 | „Session” ma dwa znaczenia. Sesja AL to grupa ekranów, a sesja hosta to terminal. „Inspect session resources” pokazuje job terminala, stopka podaje „No session attached”, a README mówi o hoście „eight sessions”. Do tego dochodzą workspace, screen, pane, window, layout i snapshot | `Commands/SelectionPalette.cs:24`, `Commands/TerminalWindow.InputBar.cs:77`, README Desktop | Słownik pojęć w START.MD lub README: Session to grupa ekranów, a Terminal to proces na hoście. Przemianować etykiety, np. „Inspect terminal resources” i „No terminal attached”. Kontrakty IPC zostają bez zmian |
| UX-03 | P2 | Nakładające się punkty wejścia: Session Manager, Browse sessions, Resume session…, Switch session, Session recovery…, Session recovery settings…, Projects & budgets…/Resource manager…, Open Resources, Inspect session resources, Layouts, Open saved workspace layout, Save layout/Take a snapshot i Open pane workspace. Session Manager i Recovery to głównie zestawy przycisków prowadzących do siebie nawzajem. Ekran powitalny i AL Home to dwie różne strony startowe | `Commands/*Palette.cs`, `Shell/TerminalWindow.Layout.cs:72`, `Shell/TerminalWindow.AlHome.cs`, zrzuty `manager.png`, `report.recovery.png`, `g1-first-run.png` | Narysować mapę nawigacji i scalić według D8: Sessions z widokami Open, Saved i Needs attention, a odzyskiwanie jako stan i akcja wiersza, bez osobnego huba. Jedna nazwa dla menedżera zasobów. Pierwsze uruchomienie pokazuje AL Home |
| UX-04 | P2 | Dwie implementacje paneli. Podziały w `TerminalWindow` oraz osobne okno `PaneWorkspaceWindow` („Open pane workspace”) z własnym paskiem zwykłych przycisków Fluent. To okno nie dziedziczy domyślnego fontu, a README podaje dla niego inne limity | `Workspaces/Panes/PaneWorkspaceWindow.cs:61-71`, `:85-90`, raport DailyTerminal L4 | Decyzja o wycofaniu lub scaleniu. Do tego czasu oznaczyć jako lab lub ukryć z palety |
| UX-05 | P2 | Zaokrąglenia i karty są sprzeczne z [zasadami makiety](../mockups/README.md#visual-rules) i preferencją użytkownika (kwadratowe rogi, bez kart). Dialog ma promień 8, toast 5, a próbki motywu 3. Przyciski Fluent bez wspólnego stylu też są zaokrąglone | `Shell/Dialogs/AlDialogHost.cs:18`, `Shell/TerminalWindow.cs:206`, `Terminal/TerminalWindow.Theme.cs:97` | Promień 0 i dialog z paskiem nagłówka oraz linią 1 px. Test DesktopDpi przechodzący drzewo wizualne i odrzucający `CornerRadius > 0` |
| UX-06 | P2 | Wspólny styl przycisków obejmuje mniejszość przycisków: 8 wywołań `WorkspaceButtonStyle.Create/ApplyTheme` wobec 26 `new Button` i kilku osobnych fabryk (`WorkspaceStyle.Compact`, `ResourceDisplay.ActionButton`, `ChromeButton`, `ActionButton`, `AddButton`). Na zrzutach wyłączone przyciski (Apply, Save current layout, Archive text…, Clear history) są wypełnione szarym tłem i wyglądają mocniej niż aktywne | `Workspaces/WorkspaceButtonStyle.cs:53`, który ma już przezroczysty stan Disabled, zrzuty `inspector.png`, `layouts.png`, `report.recovery.png` | Jedna fabryka z wariantami Primary, Secondary, Ghost i Danger. Migracja widoków. Test sprawdzający, że każdy `Button` w oknach ma przypisany wariant |
| UX-07 | P2 | Zaznaczenie list bierze akcent systemu Windows (Fluent), a nie kolor motywu. Tylko paleta nadpisuje `SystemControlHighlightList*`. Na zrzutach Sessions, Layouts i All terminals widać nasycony niebieski obok akcentu motywu | `Commands/CommandPalette.cs:55-58`; listy bez nadpisania: `Workspaces/Catalog/WorkspaceCatalogView.cs:15`, `Workspaces/Screens/LayoutsView.cs:23`, `Sessions/Overview/SessionOverviewView.cs:30`, `Extensions/TerminalWindow.Extensions.cs:22`, `Sessions/Launch/TerminalWindow.Discovery.cs:35`, `Workspaces/Snapshots/WorkspaceSnapshotDialog.cs:182` | Ustawić zasoby zaznaczenia na poziomie okna w `ApplyTheme` (`Terminal/TerminalWindow.Theme.cs`) i dla okien pomocniczych. Sprawdzić kontrast tekstu na zaznaczeniu w ośmiu motywach |
| UX-08 | P2 | Kolory stanów leżą poza motywem. Test jasności `R+G+B > 3*128` powtarza się w czterech miejscach. Ostrzeżenie `#EBC46B`, alarm `#FFB399` i ciemny alarm `#893A26` są zakodowane osobno | `Shell/Dialogs/ConfirmationDialog.cs:19-20`, `Terminal/TerminalWindow.Theme.cs:57-59`, `Workspaces/Panes/PaneHeader.cs:131`, `Workspaces/Panes/PaneWorkspaceWindow.cs:48` | Role Warning i Danger w `ThemeColors`, zgodnie z planem D2 pkt 3. Wariant jasny lub ciemny wynika z motywu, bez heurystyki |
| UX-09 | P2 | Pasek tytułu ma dwa identyczne „+” (New screen i New session). W wąskim oknie etykieta New screen znika. New session nie ma skrótu. Karty narzędzi stoją w rzędzie sesji, a „+” za nimi tworzy sesję. Karta sesji z podkreśleniem i karta narzędzia z tłem wyglądają jednocześnie na aktywne | `Shell/TerminalWindow.Chrome.cs:26`, `:89`, `Commands/ShellAction.cs:18`, zrzuty `Carbon.png` (740 px) i `report.session-tabs.png` | Różne glify i etykiety oraz podpowiedź z rodzajem obiektu. Narzędzia w osobnej grupie rzędu. Jeden sygnał aktywnej karty |
| UX-10 | P2 | Pusta fraza w palecie pokazuje kolejność dostawców, bo wszystkie pozycje dostają rank 0. Na górze są AL Home, Resume session…, Close window i Switch window, a Find, Copy i Split niżej. Kategorie w obramowanych chipach wyglądają jak przyciski. Powód blokady, np. „Connect to the session host first.”, ma kolor akcentu i wygląda jak stan pozytywny | `Commands/PaletteState.cs:54-66`, zrzuty `palette.png`, `Carbon.png` | Ranking według kontekstu widoku i ostatnio użytych operacji (D4). Chip bez ramki. Powód blokady w Muted lub Warning ze znakiem |
| UX-11 | P2 | W Find Enter przechodzi do poprzedniego trafienia, a Shift+Enter do następnego. Jest to spójne z wyszukiwaniem od najnowszych, ale odwrotne niż w przeglądarkach. Pole nie ma widocznej ramki | `Terminal/Search/TerminalSearchPanel.cs:25-26`, `:168` | Decyzja użytkownika. Opis w podpowiedzi już jest. Dodać ramkę lub tło pola z roli Field |
| UX-12 | P2 | Układ narzędzi w dużym oknie się rozjeżdża. W Settings nawigacja kończy się na 190 px, treść zaczyna na 555 px, a etykiety New sessions na 735 px. Podnawigacja zawija się w dwie kolumny. Resources to kolumna około 850 px na środku ekranu 1920 px. Ekran powitalny to mały blok w pustym oknie | zrzuty `settings.png`, `resources.png`, `g1-first-run.png` | Stała lewa krawędź treści, siatka z `WorkspaceStyle`, pionowa podnawigacja. Szerokość treści zgodna z gęstością Compact |
| UX-13 | P2 | Tekst jest przycięty, a objaśnień jest za dużo. W Budgets akapit „Save stores settings only…” urywa się w połowie wiersza. Budgets, Recovery i Session Manager wyjaśniają działanie akapitami | zrzut `report.budgets.png`, `Resources/Budgets/BudgetWindow.cs` | Krótkie etykiety, szczegóły w podpowiedzi lub panelu szczegółów. Test DesktopDpi wykrywający przycięty `TextBlock` przy 100–200% DPI |
| UX-14 | P3 | Identyfikatory techniczne są na pierwszym planie: PID w tytułach i pasku stanu, „Host 29432”, „Terminal PIDs 1104 · 1172 · 2220”, nazwy „Session 3580384e”. W kolumnie Inherited trzy razy pojawia się „Unavailable” jako wartość. TERMINAL-DAILY §1 zakłada pracę bez znajomości PID | `Commands/TerminalWindow.InputBar.cs:75`, `Workspaces/Panes/PaneHeader.cs:186`, zrzuty `manager.png`, `inspector.png`, `report.budgets.png` | PID w szczegółach i podpowiedziach. Nazwy domyślne z projektu lub katalogu. „—” z wyjaśnieniem zamiast powtarzanego słowa |
| UX-15 | P3 | Formaty dat są niespójne: `MM-dd HH:mm UTC`, `yyyy-MM-dd HH:mm UTC` i czas lokalny `g`. Sąsiednie ekrany pokazują różne strefy czasowe | `Workspaces/Screens/LayoutsView.cs:109`, `Workspaces/Snapshots/WorkspaceSnapshotDialog.cs:191`, `Sessions/Recovery/TerminalWindow.RecoveryHub.cs:62`, `Workspaces/Catalog/WorkspaceCatalogView.cs:198` | Jeden formatter: czas lokalny, opcjonalnie czas względny, pełna data w podpowiedzi |
| UX-16 | P1 | Domyślne limity terminala to 5% CPU hosta, 16 procesów i 1 GiB commit. Inspector pozwala tylko obniżyć limit (zakres 0,01–5%). Build .NET lub npm na tych limitach będzie wolny albo przekroczy limit procesów. D3 pkt 6 odkłada tę decyzję | README Desktop („Limits and troubleshooting”), zrzut `inspector.png` | Decyzja użytkownika, np. profil „Daily” z wyższym limitem, limit wyłączony domyślnie lub limit tylko dla domen tła. Wskaźnik pozostaje jawny |
| UX-17 | P3 | Siatka jest ograniczona do 240×100. Na 4K lub monitorze ultrawide terminal nie wypełnia okna | `Terminal/TerminalView.cs:63-65` | Zmierzyć koszt ramki przy większej siatce. Do tego czasu oznaczyć wolny obszar |
| UX-18 | P3 | W pasku stanu przyciski Terminal i Commands stoją obok tekstu trybu („Palette”, „Settings”, „Find”) w tym samym stylu. Tylko tryb Terminal ma opis „Keys go to…” | `Commands/TerminalWindow.InputBar.cs:72-79` | Pełny opis celu dla każdego trybu. Tekst wizualnie oddzielony od przycisków |
| UX-20 | P2 | Dialog potwierdzenia rozpoznaje akcję destrukcyjną po tekście przycisku (`action == "End terminal"` lub prefiks `"Delete "`). Zmiana etykiety lub tłumaczenie po cichu przywraca zatwierdzanie Enterem i zwykły kolor. Karty LUNA przewidywały jawny rodzaj operacji, ale kod wciąż porównuje tekst | `Shell/Dialogs/ConfirmationDialog.cs:17`, `:43`, 12 wywołań `ConfirmAsync` | Parametr rodzaju (Neutral, Destructive, CreatesProcesses) przekazywany przez wywołujących. Test ze zmienioną etykietą |
| UX-19 | P3 | Szczegóły drobniejsze: Explorer nachodzi na ekran powitalny bez przyciemnienia i ucina tekst. Tytuł „Session Manager” powtarza się w nagłówku dialogu i w treści. W Settings przycisk „Choose theme…” dubluje próbki motywów | zrzuty `overview-detached.png`, `manager.png`, `settings.png` | Szlif po UX-03 i UX-05 |

### Kolejność prac UX

1. UX-01, UX-20 i UX-02, bo dotyczą bezpieczeństwa wejścia, potwierdzeń i słownictwa. Bez zmian protokołu, z testami DesktopDpi i AL.Desktop.Tests.
2. UX-05 do UX-08 w jednym PR stylu: role w `ThemeColors`, zaznaczenie list, przyciski i promienie. Zrzuty w ośmiu motywach przy 100% i 200%, jak w D2 pkt 5.
3. UX-03 i UX-09 jako projekt nawigacji. Najpierw mapa ekranów i akcji do akceptacji przez użytkownika, potem wdrożenie.
4. UX-10 i UX-14 do UX-15 przy kontynuacji D4 i D8.
5. UX-16 wymaga decyzji produktowej przed jakąkolwiek zmianą limitów.

## 7. Rozjazd dokumentacji z kodem

| Twierdzenie | Dokument | Kod | Zgodność |
|---|---|---|---|
| 8 sesji na hoście | README Desktop:127 | `src/Features/**/SessionDomainPolicy.cs:10` | Tak |
| 12 połączeń klientów | README Desktop:127 | `Listeners.cs:13` (liczba bez nazwy) | Tak |
| 16 procesów, 1 GiB, 5% CPU | README:130, README Desktop:127 | `TerminalResourceSnapshot.cs:25-28` | Tak |
| **100 wierszy historii** | README:58, README Desktop:119, TERMINAL-DAILY:24 | Silnik trzyma 10 000 wierszy (`src/Terminal/AL.Terminal/Sessions/TerminalScreen.cs:22-24`, `TerminalHistoryPage.cs:10`). 100 to tylko liczba wierszy w ramce (`TerminalScreen.cs:94`). Desktop doczytuje strony (`Terminal/TerminalView.History.cs:66`), a Find ma przycisk Earlier | **Nie, dokumentacja sprzed L1** |
| **Wklejanie jednej linii w pane workspace** | README Desktop:88 | Wspólna ścieżka `TerminalPaste.RunAsync` (`Shell/TerminalWindow.cs:157`, `Workspaces/Panes/WorkspacePaneView.cs:159`) | **Nie, dokumentacja sprzed D6** |
| 8192 jednostki wklejania | README Desktop:120 | `Terminal/TerminalInput.cs:8` | Tak |
| Siatka 240×100 | README Desktop:121 | `CommandPolicy.cs:33,95`, `Terminal/TerminalView.cs:64` | Tak |
| Wygaśnięcie hosta po około 5 s | README Desktop:37 | `OwnerLifetime.cs:38` | Tak |
| Archiwum 500 wierszy, 64 KiB, 24 h, 32 sesje | README:89 | `TerminalArchiveMaintenance.cs:23`, `TerminalArchiveStore.cs:9,11` | Tak |
| Historia Commands 50 pozycji, katalog co 2 s | README Desktop:55, README:87 | `AlcHistory.cs:9`, `TerminalWindow.Folders.cs:8` | Tak |

Poprawka dokumentacji wymaga angielskiego tekstu w obu README (reguła AGENTS.md) i aktualizacji wiersza 24 w TERMINAL-DAILY.

## 8. Lista zadań dla kolejnego agenta

### Decyzje użytkownika

Poniższe decyzje blokują część zadań. Pozostałe zadania można zacząć bez nich.

| ID | Pytanie | Blokuje |
|---|---|---|
| Q-1 | Usunąć lub przenieść zagnieżdżony klon `AL/`? | Czysty indeks CodeGraph (H-01) |
| Q-2 | Polityka sprzątania `artifacts/` (192,8 GB) oraz docelowe miejsce paczek i `session-runtime` wobec reguły `F:\Build`. Narzędzie `prune.py` już istnieje, otwarta pozostaje zgoda na czyszczenie istniejących danych ([wyniki](../evidence/DISK-HYGIENE-01/results.md)) | H-02, H-03, każdą publikację Native AOT na E: |
| Q-3 | Domyślne limity terminala do codziennej pracy (5% CPU, 16 procesów, 1 GiB) | UX-16 |
| Q-4 | Kierunek Enter w Find, przyszłość `PaneWorkspaceWindow`, sondy w produkcyjnym EXE | UX-11, UX-04, A-08 |

### Kolejność prac

| # | Zadanie | Pliki startowe | Kryterium odbioru |
|---|---|---|---|
| 1 | Dokończyć zmiany robocze stanu zajętości przed commitem: ustalenia §4 nr 1, 2, 3, 5, 6 i 7 oraz brakujące próby DesktopDpi z sekcji Odbiór planu | `Sessions/Hosts/HostListPresenter.cs`, `TerminalWindow.Manager.cs`, `Shell/Feedback/*`, `Shell/TerminalWindow.Layout.cs`, `Workspaces/Screens/TerminalWindow.Screens.cs`, `tests/Unit/Apps/AL.Desktop.Tests/HostListPresenterChecks.cs`, `tests/Integration/Desktop/DesktopDpi/` | Test sekwencji Open, Refresh, Open. Widok renderuje tylko `Rows()`. Nazwa dostępna New screen zawiera skrót. 14/14 Release i `preview`/`snapshot-probe` na Native AOT |
| 2 | Szybkie poprawki: A-06 (znaki), UX-20 (rodzaj potwierdzenia), H-04 (pusty katalog), dokumentacja z §7 | `Shell/TerminalWindow.cs:108,112`, `Shell/Dialogs/ConfirmationDialog.cs` i 12 wywołań `ConfirmAsync`, README główny i Desktop | Kontrola `Â\|â€` bez trafień. Test potwierdzenia ze zmienioną etykietą zachowuje Cancel. README po angielsku |
| 3 | Odporność klienta sesji: A-01, A-02, A-03 | `src/Sessions/AL.Session.Client/Lane.cs`, `Sessions/SessionController.cs`, `SessionResourceAccess`, `src/Sessions/AL.Session.Contracts/`, `Program.cs` | Test wstrzykniętego timeoutu w `ReadResourcesAsync` kończy się `LostAsync` i ponownym połączeniem. Wszystkie kody hosta mają stałe i opisy. Wyjątek w handlerze UI trafia do paska stanu bez zamknięcia aplikacji |
| 4 | Bezpieczeństwo wejścia w UI: UX-01 i UX-02 | `Workspaces/Panes/*`, `Workspaces/Screens/TerminalWindow.Screens.cs`, `Commands/*Palette.cs`, `Commands/TerminalWindow.InputBar.cs` | DesktopDpi: obrys fokusu dla panelu głównego i dodatkowego o kontraście co najmniej 3:1 w ośmiu motywach. Dwa panele tej samej powłoki mają różne nazwy |
| 5 | PR stylu: UX-05 do UX-08 | `Terminal/ThemeColors.cs`, `Terminal/TerminalWindow.Theme.cs`, `Workspaces/WorkspaceButtonStyle.cs`, `Shell/Dialogs/AlDialogHost.cs`, listy z UX-07 | Zrzuty w ośmiu motywach przy 100% i 200% (D2 pkt 5). Brak `CornerRadius > 0`. Każdy przycisk ma wariant. Zaznaczenie list w kolorach motywu |
| 6 | `TerminalWindow`, kroki 1–2 z §5 | `Workspaces/Panes/TerminalWindow.Panes.cs`, `Workspaces/Screens/TerminalWindow.ScreenMoves.cs`, `Shell/TerminalWindow.cs` | Bez zmiany zachowania. 14/14, `workspace-probe` i `snapshot-probe` |
| 7 | Mapa nawigacji do akceptacji, potem wdrożenie: UX-03, UX-09, UX-10 | `Shell/TerminalWindow.Chrome.cs`, `Shell/TerminalWindow.AlHome.cs`, `Sessions/Hosts/*`, `Sessions/Recovery/TerminalWindow.RecoveryHub.cs`, `Commands/PaletteState.cs` | Jedna strona startowa. Każda funkcja sesji ma jedno główne miejsce i opisane skróty |
| 8 | Pomiar i decyzja: A-04 (połączenie na panel) i A-05 (blokada zapisu) | `Workspaces/Panes/WorkspacePaneView.cs`, `src/Apps/AL.SessionHost/Sessions/OwnedSession.cs`, `Listeners.cs` | Próba 4 paneli w 3 oknach bez wyczerpania połączeń. Zator wejścia nie blokuje odczytu obserwatora |
| 9 | Harness testów i `tools/test.ps1` z wynikiem na `F:\Build` (§5 Luki w testach) | `tests/**/Program.cs`, nowy `tools/test.ps1` | Jedno polecenie uruchamia 14 programów, kontynuuje po błędzie i zwraca kod wyjścia. Testy dziedziczą `Directory.Build.props` |

Po tej liście wracają zadania z [raportu DailyTerminal](../evidence/AVALONIA-SESSIONS/DailyTerminal/results.md): globalna rezerwacja odzyskiwania terminala między oknami, font w odłączonych oknach, pomiar dużego `ls` w PowerShell i `history-probe` 100/10 000.

### Wynik REVIEW-FIX-01

| Zadanie z §8 | Status | Dowód |
|---|---|---|
| 1 · Zajętość | PASS | Presenter i DesktopDpi, z próbami wcześniejszych błędów oraz `preview` i `snapshot-probe` na Native AOT. Próby launchera używają symulacji. |
| 2 · Etykiety, potwierdzenia i dokumentacja | PASS | Kontrola kodowania, test potwierdzenia ze zmienioną etykietą, angielskie README i usunięty pusty katalog H-04. |
| 3 · Odporność klienta i granice UI | PASS | Wstrzyknięty timeout potoku z ponownym połączeniem, zgodność kodów v1, bezpieczny komunikat dyspozytora i pasek stanu aktywnego splitu. |
| 4 · Bezpieczeństwo wejścia | PASS w zakresie UX-01 i C8 | DesktopDpi potwierdza obrys, kontrast, fokus klawiaturą i nazwy paneli. Testy obejmują etykiety terminala i wyszukiwanie dawnego tytułu polecenia. |
| 5 · Styl UX-05–UX-08 | PASS w zakresie C3–C6 | Motyw zaznaczenia, promienie, warianty i 96 zrzutów ośmiu motywów przy 100% i 200%. |
| 6–9 i Q-1–Q-4 | NOT RUN w tej iteracji | Dalszy zakres pozostaje w tabelach powyżej. |

Pełne wyniki, dowody regresji i ścieżki paczki zawiera [raport REVIEW-FIX-01](../evidence/REVIEW-FIX-01/results.md).

### Zasady dla wykonawcy

- `rtk proxy` dla każdego polecenia. CodeGraph na start z pominięciem `AL/` (H-01). Wynik buildu, publikacji i testów oraz `TEMP`/`TMP` na `F:\Build\AL\<zadanie>`. Nie zapisywać pod `E:\Git\AL\artifacts`, dopóki Q-2 jest otwarte.
- Nie usuwać `artifacts/` ani katalogów z działającym hostem. Nie restartować komputera użytkownika (L5).
- Każda zmiana UI ma próbę DesktopDpi lub AL.Desktop.Tests i zrzut bez danych prywatnych.

## 9. Czego nie sprawdzono

- Build Debug, publikacja Native AOT, `regression.py`, `tests/Integration/WindowRecovery/run.py` i pomiar rozmiaru EXE z sondami i bez nich.
- Odtworzenie na żywym hoście A-01 (zawieszony kanał), A-04 (wyczerpanie 12 połączeń) i A-05 (blokada zapisu).
- Wygląd stanów zajętości i przycięcie etykiet przy rzeczywistym DPI. Zrzuty UX pochodzą sprzed bieżących zmian roboczych.
- Czytnik ekranu, IME, AltGr i aplikacje TUI. Rzeczywisty launcher drugiego Desktop, timeout i zamknięcie dialogu w trakcie uruchamiania.
- Kontrast renderowanych kontrolek. Plan D2 liczy kontrast z wartości RGB.

## 10. Punkt wznowienia

Stan po [REVIEW-FIX-01](REVIEW-FIX-01.md) z 20.12.2026. Zadania 1–5 przeszły odbiór w zakresie iteracji. Debug i Release uzyskały po 14/14, `tools/r02` 49/49, makieta 6/6, Native AOT 8/8 i WindowRecovery PASS. [Raport](../evidence/REVIEW-FIX-01/results.md) wskazuje paczkę na F:, dowody wcześniejszych błędów i scenariusze poza pomiarem.

Odbiór dotyczy lokalnego drzewa na `63455c4`. Następna czynność po zgodzie użytkownika to podział zmian na cztery commity opisane w raporcie. Decyzje Q-1–Q-4 i zadania 6–9 pozostają w §8.

Uzupełnienie dotyczące układu, wyrównania i rytmu interfejsu: [UI-LAYOUT-REVIEW](UI-LAYOUT-REVIEW.md).
