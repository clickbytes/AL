# REVIEW-FIX-01 · poprawki po przeglądzie z 20.12.2026

Plan wykonawczy dla prowadzącego i trzech wykonawców. Źródło ustaleń: [przegląd projektu](PROJECT-REVIEW.md), zwłaszcza §4, §5, §6 i §8. Wymagania stanu zajętości pochodzą z [DESKTOP-BUSY-FEEDBACK](DESKTOP-BUSY-FEEDBACK.md). Język wizualny opisuje [TERMINAL-DAILY §6](TERMINAL-DAILY.md) i [zasady makiety](../mockups/README.md#visual-rules).

## 1. Stan bazowy i cel

- Gałąź `main`, HEAD `63455c4`. W drzewie roboczym są niezacommitowane zmiany stanu zajętości: 19 zmienionych plików oraz nowe `src/Apps/AL.Desktop/Shell/Feedback/` i `Shell/ScreenOptionsMenu.cs`. Managed Release buduje się bez ostrzeżeń, 14/14 programów i `tools/r02` 48/48 przechodzą (PROJECT-REVIEW §3).
- Cel iteracji: zamknąć zadania 1–5 z PROJECT-REVIEW §8 w zakresie, który nie czeka na decyzje użytkownika. Wynik ma zachować 14/14 w Debug i Release oraz 8/8 w regresji Native AOT.
- **Poza zakresem**, bo czeka na decyzję Q-1–Q-4: usuwanie `AL/` i `artifacts/`, katalog wyjścia `run.ps1`, domyślne limity terminala, kierunek Enter w Find, wycofanie `PaneWorkspaceWindow` i wyłączenie sond z buildu. Poza zakresem są też przeprojektowanie nawigacji (UX-03, UX-09, UX-10), A-04, A-05 i podział `TerminalWindow`. Te zadania należą do kolejnej iteracji.

## 2. Zespół

Tryb `/goal`: prowadzący i trzech wykonawców, łącznie 4 agentów. Deleguje wyłącznie prowadzący. Wykonawcy pracują równolegle w tym samym drzewie roboczym z rozłącznymi plikami.

| Wątek | Zakres | Ustalenia |
|---|---|---|
| A · stan zajętości | Dokończenie zmian roboczych w Session Managerze i przyciskach | PROJECT-REVIEW §4 nr 1–8, DESKTOP-BUSY-FEEDBACK „Odbiór” |
| B · odporność klienta | Zamknięty kanał, kody błędów, globalna obsługa wyjątków | A-01, A-02, A-03 |
| C · bezpieczeństwo wejścia i styl | Fokus paneli, potwierdzenia, role kolorów, zaznaczenie list, promienie, przyciski, teksty | UX-01, UX-02 (etykiety), UX-05–UX-08, UX-20, A-06 |

## 3. Zasady wspólne

Prowadzący przekazuje każdemu wykonawcy tę sekcję w całości, razem z jego kartą z §5.

- Od pierwszego polecenia używaj `rtk proxy <polecenie>`. Analizę zacznij od `codegraph_explore` z nazwami ze swojej karty. Przed zmianą sygnatury sprawdź wywołujących (`rtk proxy codegraph callers <symbol>`). **Odrzucaj wyniki spod `AL/`**: to zagnieżdżony stary klon, który CodeGraph też indeksuje. Nie uruchamiaj `codegraph init`.
- **Wynik buildu na F:.** Każdy wątek ma katalog `F:\Build\AL\fix01-<a|b|c|lead>`. `TEMP` i `TMP` procesu buildu i testów wskazują `<katalog>\tmp`. Nie zapisuj niczego pod `E:\Git\AL\artifacts`. Nie usuwaj `AL/` ani `artifacts/`.
- **Własność plików** jest w kartach. Nie edytuj cudzych plików i nie cofaj cudzych zmian. Jeżeli potrzebujesz zmiany w cudzym pliku, wyślij prowadzącemu dokładną sygnaturę, miejsce i powód, a pracę kontynuuj obok. Wyjątek: w `tests/Unit/Apps/AL.Desktop.Tests/Program.cs`, `tests/Integration/Desktop/DesktopDpi/Program.cs` i `Program.cs` innych projektów testowych wolno tylko dopisać własne wiersze rejestracji. Przed edycją przeczytaj aktualną treść.
- Nie twórz drugiej ścieżki wykonania. SOLID i SRP również w testach: jedna próba to jeden przypadek. Tekst widoczny dla człowieka trzymaj osobno od identyfikatorów, kodów protokołu i nazw automatyzacji. Nie rozpoznawaj działania po tekście przycisku.
- Format przewodowy, migawki i ustawienia pozostają bez zmian. Wartości kodów błędów protokołu się nie zmieniają.
- Nie wykonuj commitów ani push.
- Build innego wątku może chwilowo nie kompilować się w trakcie edycji. Ponów po minucie. Jeśli błąd w cudzym pliku utrzymuje się ponad 10 minut, zgłoś go prowadzącemu z komunikatem kompilatora.
- Każdy podpunkt kończy się kompilowalnym stanem i testem, który wykrywa błąd sprzed zmiany.

### Build i testy wątku

~~~powershell
$core = "$env:LOCALAPPDATA\Temp\AL-VTAlt0003\pkg\lib\net10.0\Devolutions.Terminal.Core.dll"   # przed zmianą TEMP
$modules = 'E:\Git\AL\artifacts\dsModuleApps'
$root = 'F:\Build\AL\fix01-a'   # b, c lub lead
New-Item -ItemType Directory -Force "$root\tmp", "$root\logs" | Out-Null
$env:TEMP = "$root\tmp"; $env:TMP = $env:TEMP
$build = "$root\dotnet\Release"
rtk proxy dotnet build tests/Unit/Apps/AL.Desktop.Tests -c Release --artifacts-path $build "-p:CorePath=$core" "-p:ModuleAppsRoot=$modules" -nodeReuse:false -p:UseSharedCompilation=false
$exe = @(Get-ChildItem "$build/bin/AL.Desktop.Tests/*/AL.Desktop.Tests.exe")
rtk proxy $exe[0].FullName
~~~

Dla DesktopDpi zamień projekt na `tests/Integration/Desktop/DesktopDpi`. Zmienna `AL_PALETTE_EVIDENCE=<katalog>` zapisuje zrzuty. Pozostałe projekty testowe mają ścieżki w `AL.slnx`.

### Raport wykonawcy

Raport ma najwyżej 600 słów i zawiera:

- zmienione i nowe pliki;
- każdą próbę z poleceniem, wynikiem PASS/FAIL/NOT RUN i ścieżką logu;
- dla każdego podpunktu przykład błędu wykrywanego przez nowy test;
- otwarte ryzyka;
- prośby o zmiany w cudzych plikach.

## 4. Uzgodnione interfejsy

Wykonawcy nie zmieniają tych interfejsów bez zgody prowadzącego.

| Właściciel | Interfejs | Konsumenci |
|---|---|---|
| C | `internal enum ConfirmationKind { Neutral, Destructive }` w `Shell/Dialogs/ConfirmationDialog.cs`. `ConfirmationDialog.ShowAsync(Window owner, TerminalTheme theme, string title, string message, string action, ConfirmationKind kind)` i `TerminalWindow.ConfirmAsync(string title, string message, string action, ConfirmationKind kind)` | Wszystkie wywołania `ConfirmAsync`, zmienia je C. `TerminalPaste` używa `Neutral` |
| C | Role w `ThemeColors`: `Warning`, `Danger`, `OnDanger` oraz `TerminalTheme.IsLight` jako jawna właściwość motywu, bez heurystyki RGB | A i B, jeśli potrzebują kolorów stanu |
| B | `internal static class UiCommand { internal static Task RunAsync(Func<Task> action, string operation); }` w nowym `Shell/Errors/UiCommand.cs`. Wyjątki inne niż anulowanie trafiają do `UiFailureReporter` i paska stanu, bez zamykania aplikacji | Po integracji prowadzący przenosi na `UiCommand` pozostałe metody `async void` |
| B | `SessionLaneClosedException` i `SessionProtocolException` (z właściwością `Code`) w `AL.Session.Client`. Oba wyjątki dziedziczą po `InvalidOperationException`, więc istniejące bloki `catch` nie zmieniają zachowania | Bramki operacji w `SessionController` i `SessionResourceAccess` |
| A | `OperationButtonState.SetLabel` zachowuje osobną nazwę dostępną w stanie bezczynności | `Shell/TerminalWindow.Layout.cs`, `Sessions/Hosts/TerminalWindow.Manager.cs` |

## 5. Karty wykonawców

Ścieżki bez prefiksu są względem `src/Apps/AL.Desktop/`.

### Wątek A · dokończenie stanu zajętości

**Start CodeGraph** · `HostListPresenter HostListState Rows ShowManagerAsync OperationButtonState SetLabel Begin PendingLabel HostBrowser`.

**Pliki A:**

- `Sessions/Hosts/HostListPresenter.cs`, `Sessions/Hosts/TerminalWindow.Manager.cs`, `Sessions/Hosts/HostBrowser.cs`;
- `Shell/Feedback/**`, `Shell/TerminalWindow.Layout.cs`, `Shell/TerminalWindow.Chrome.cs`, `Shell/ScreenOptionsMenu.cs`;
- `Terminal/Search/TerminalSearchPanel.cs`, `Workspaces/Catalog/WorkspaceCatalogView.cs`, `Workspaces/Screens/LayoutsView.cs`, `Workspaces/Screens/TerminalWindow.Screens.cs`, `Resources/Budgets/BudgetWindow.cs`;
- `Diagnostics/Workspaces/WorkspaceSnapshotProbe.Manager.cs`;
- `tests/Unit/Apps/AL.Desktop.Tests/HostListPresenterChecks.cs` i nowe pliki testów A w tym projekcie;
- nowy `tests/Integration/Desktop/DesktopDpi/BusyFeedbackChecks.cs`;
- `docs/plans/DESKTOP-BUSY-FEEDBACK.md`.

**Nie edytuj** `Shell/TerminalWindow.cs`, `Commands/**`, plików motywu, paneli i dialogów.

1. **A1 · ponowne uruchomienie.** `HostListPresenter.cs:77-78` czyści `LaunchRequested` przy każdym udanym odświeżeniu. Zachowuj żądanie dla tożsamości (PID i czas startu) nadal obecnych na liście. Usuń je dla tożsamości, które zniknęły. Test: Open, Refresh, Open na tym samym wierszu wywołuje `open` raz. Drugi test: po zniknięciu hosta i powrocie z innym czasem startu wiersz jest znowu dostępny.
2. **A2 · jedno źródło stanu.** Widok w `TerminalWindow.Manager.cs:92-107` renderuje wyłącznie `HostListState.Rows()`, łącznie z etykietą, dostępnością i notatką wiersza. Logika przechodzi do stanu lub presentera. Test: przy `FailedTarget` etykieta „Refresh before retry” jest taka sama przed przebudową wierszy i po niej.
3. **A3 · nieaktualne wyniki.** Po nieudanym odświeżeniu z wcześniejszymi danymi wiersze mają widoczne oznaczenie nieaktualności, a Open jest niedostępny z powodem „Refresh to retry”. Wykorzystaj `Stale` i `HasRows`.
4. **A4 · komunikaty.** Rozdziel komunikat sekcji od notatki wiersza (`Manager.cs:105`). Kolejny nieudany Refresh nie usuwa błędu uruchomienia przy wierszu.
5. **A5 · nazwa dostępna.** `Shell/TerminalWindow.Layout.cs:116` i `Shell/Feedback/OperationButtonState.cs:14` nadpisują nazwę „New screen · Ctrl+Shift+T” ustawianą w `Shell/TerminalWindow.Chrome.cs:26`. W stanie bezczynności zachowaj pełną nazwę ze skrótem, w trakcie pracy podaj opis operacji. Test: po odświeżeniu nazwa automatyzacji `NewTerminalTab` zawiera `Ctrl+Shift+T`.
6. **A6 · duplikat w palecie.** Polecenia Observe (`Workspaces/Screens/TerminalWindow.Screens.cs:126`) pokazują „PowerShell · 1234” w tytule i w celu. Zostaw to tylko w celu. `Commands/CommandPalette.cs` zostaje bez zmian.
7. **A7 · ucięte etykiety.** `Shell/Feedback/OperationButtonState.Scope.cs:24-25` ustala szerokość etykiety bezczynnej. Minimalna szerokość ma mieścić dłuższą z etykiet. Szerokość przycisku pozostaje stała w czasie operacji. Sprawdź „Searching…”, „Loading layouts…”, „Opening session…”, „Restoring…”, „Saving…” i „Opening host…”.
8. **A8 · testy.** Podziel `HostListPresenterChecks.ReloadAndOpenAsync` na niezależne przypadki: pierwsze ładowanie, odświeżenie z zachowaniem wierszy, błąd z ponowieniem, zniknięcie hosta, podwójne kliknięcie, ponowne użycie PID, spóźniony wynik po zamknięciu oraz A1–A4. Steruj zakończeniem operacji z testu, bez zegara.
9. **A9 · DesktopDpi.** `BusyFeedbackChecks.cs` sprawdza:
   - przypisanie stanu do właściwego przycisku;
   - stałą szerokość i wysokość;
   - zmianę motywu w trakcie operacji bez utraty stanu;
   - dłuższe etykiety przy 100–200% DPI;
   - nazwy dostępne przed operacją, w trakcie i po niej;
   - działanie przewijania i Close w trakcie otwierania hosta.

   Launcher jest symulowany, jak w istniejącej próbie.
10. **A10 · dokumentacja.** Zaktualizuj „Punkt wznowienia” w DESKTOP-BUSY-FEEDBACK. Próg 150 ms, komunikat „Still…” i animacje pozostają kolejnym etapem (wiersz 21 planu).

**Odbiór A:**

- AL.Desktop.Tests i DesktopDpi przechodzą w Release, nowe przypadki obejmują A1–A9;
- `rtk proxy git -c core.whitespace=cr-at-eol diff --check` bez uwag;
- widok Session Managera nie zawiera własnej logiki etykiet ani dostępności.

### Wątek B · odporność klienta sesji

**Start CodeGraph** · `Lane CallAsync SessionController RunAsync RunExtensionAsync LostAsync SessionResourceAccess SessionFailure Describe SessionOutputFollower OwnedSession WriterLease ExtensionHostService`.

**Pliki B:**

- `src/Sessions/**`, `src/Apps/AL.SessionHost/**`;
- w Desktop: `Sessions/SessionController.cs`, `Sessions/SessionResourceAccess.cs`, `Sessions/SessionFailure.cs`, `Sessions/SessionConnection.cs`, `Sessions/SessionControl.cs`, `Sessions/Connection.cs`, `Sessions/SessionOutputFollower.cs`;
- `Extensions/ExtensionHostService.cs`;
- `Resources/Budgets/CpuBudgetChange.cs`, tylko zamiana napisów kodów;
- `Program.cs`, nowy katalog `Shell/Errors/`, nowy `Shell/TerminalWindow.Failures.cs`;
- `Terminal/TerminalResizeController.cs`, `Sessions/Launch/TerminalWindow.Discovery.cs`;
- testy w `tests/Unit/Sessions/AL.Session.Client.Tests/`, `tests/Unit/Apps/AL.SessionHost.Tests/` oraz nowe pliki B w `tests/Unit/Apps/AL.Desktop.Tests/`.

**Nie edytuj** `Sessions/Hosts/**`, `Shell/TerminalWindow.cs` ani plików A i C.

1. **B1 · wyjątki kanału.**
   - Obecnie `src/Sessions/AL.Session.Client/Lane.cs:45-52` zamyka potok przy każdym błędzie. Błąd hosta staje się `InvalidOperationException(reply.Error)`, a kolejne wywołanie na zamkniętym potoku daje `ObjectDisposedException`, czyli podklasę `InvalidOperationException`.
   - Dodaj flagę zamknięcia. Po zamknięciu `CallAsync` od razu rzuca `SessionLaneClosedException`, a błąd hosta staje się `SessionProtocolException(code)`.
   - `Message` pozostaje kodem, bo `SessionFailure.Describe(exception.Message)` zależy od niego.
   - Przed zmianą sprawdź w CodeGraph wszystkich wywołujących `Lane.CallAsync` i metody `SessionClient`. W Desktop wyjątek `InvalidOperationException` jest łapany w 64 plikach, więc nowe typy muszą pozostać jego podklasami.
2. **B2 · jeden klasyfikator.**
   - Nowa klasa `Sessions/SessionCallFailure.cs` rozstrzyga: anulowanie przez czas życia klienta, utrata połączenia lub komunikat protokołu.
   - Utrata połączenia obejmuje `SessionLaneClosedException`, `IOException`, `InvalidDataException` i timeout spoza czasu życia klienta.
   - Klasyfikatora używają `SessionController.RunAsync` (`:310-330`), `RunExtensionAsync` (`:175-187`) i `SessionResourceAccess.RunAsync` (`:94-115`). Utrata połączenia zawsze prowadzi do `LostAsync`.
   - Test z wstrzykniętym timeoutem w `ReadResourcesAsync`: kanał się zamyka, wywoływane jest `LostAsync`, a kolejne wywołanie po ponownym połączeniu działa.
3. **B3 · kody błędów.**
   - `src/Sessions/AL.Session.Contracts/Protocol/SessionErrorCodes.cs` zawiera stałe i tablicę `All`, bez refleksji ze względu na AOT. Wartości są identyczne z obecnymi napisami.
   - Zamień literały w hoście i Desktop: m.in. `OwnedSession.cs`, `WriterLease.cs`, `SessionFailure.cs`, `SessionOutputFollower.cs:41`, `ExtensionHostService.cs:132-136` i `CpuBudgetChange.cs`. Łącznie jest około 31 miejsc w 13 plikach. Znajdź je przez `rtk proxy rg` dla każdej wartości.
   - Testy: każdy kod z `All` ma opis w `SessionFailure`, a wartości przewodowe są równe literałom sprzed zmiany.
4. **B4 · globalna obsługa wyjątków.**
   - W `Program.cs` dodaj `TaskScheduler.UnobservedTaskException` (oznacz jako zaobserwowany i zapisz) oraz `AppDomain.CurrentDomain.UnhandledException` (tylko zapis).
   - Dodaj też obsługę wyjątków dyspozytora Avalonia, jeśli przypięta wersja ją udostępnia. Sprawdź to w pakiecie, nie zakładaj.
   - `Shell/Errors/UiFailureReporter.cs` zapisuje typ, komunikat i stos, bez treści terminala, schowka i ścieżek użytkownika poza stosem. Pokazuje krótki komunikat w pasku stanu aktywnego okna przez `Shell/TerminalWindow.Failures.cs`.
   - Jeżeli Desktop ma już mechanizm logów diagnostycznych, użyj go. W przeciwnym razie zaproponuj miejsce prowadzącemu przed zapisem na dysk.
5. **B5 · `UiCommand`.**
   - Interfejs z §4.
   - Zastosuj go w `Terminal/TerminalResizeController.cs:43` i `Sessions/Launch/TerminalWindow.Discovery.cs:74`.
   - Pozostałe metody `async void` zgłoś prowadzącemu z miejscem i proponowaną zmianą: `Commands/TerminalWindow.Commands.cs:182`, `Workspaces/Panes/PaneWorkspaceWindow.cs:253`, `Workspaces/Snapshots/WorkspaceSnapshotDialog.cs:54`.
   - Test: wyjątek w akcji trafia do reportera i nie wychodzi z `RunAsync`, a anulowanie nie jest raportowane.

**Odbiór B:**

- AL.Session.Client.Tests, AL.SessionHost.Tests, AL.Desktop.Tests i AL.Terminal.Tests przechodzą w Release;
- nowe testy obejmują B1–B5;
- w kodzie hosta i Desktop nie ma literałów kodów spoza `SessionErrorCodes`;
- protokół v1 i R02 bez zmian. Starszy host ze zmienionym klientem zgłasza te same kody.

### Wątek C · bezpieczeństwo wejścia i spójny wygląd

**Start CodeGraph** · `PaneHeader WorkspacePaneView UpdateBorder primaryPaneContent RefreshPrimaryPaneHeader ConfirmationDialog ConfirmAsync AlDialogHost ThemeColors TerminalTheme ApplyTheme WorkspaceButtonStyle ShowInputDestination`.

**Pliki C:**

- `Workspaces/Panes/**`, `Shell/Dialogs/**`, `Shell/TerminalWindow.cs`, `Shell/AlWindow.cs`, `Shell/TerminalWindow.AlHome.cs`, `Shell/WorkspaceToolHost.cs`;
- `Terminal/ThemeColors.cs`, `Terminal/TerminalTheme.cs`, `Terminal/TerminalWindow.Theme.cs`;
- `Workspaces/WorkspaceButtonStyle.cs`, `Workspaces/WorkspaceStyle.cs`;
- `Commands/TerminalWindow.InputBar.cs`, `Commands/SelectionPalette.cs`;
- tylko wywołania `ConfirmAsync`: `Commands/TerminalWindow.Commands.cs`, `Sessions/Overview/TerminalWindow.OverviewActions.cs`, `Sessions/Recovery/TerminalWindow.RecoverScreen.cs`, `TerminalWindow.RecoverySettings.cs`, `TerminalWindow.RecoveryTool.cs`, `Sessions/TerminalWindow.Detach.cs`, `Terminal/Archive/TerminalWindow.Archive.cs`, `Workspaces/Catalog/TerminalWindow.SavedDeletion.cs` i `Terminal/TerminalPaste.cs`;
- `Settings/SettingsView.cs`, `Resources/Monitoring/**`, `Resources/Budgets/BudgetNavigator.cs`, `Sessions/Overview/**`, `Workspaces/Snapshots/WorkspaceSnapshotDialog.cs`;
- testy: `tests/Unit/Apps/AL.Desktop.Tests/ThemeColorChecks.cs` i nowe pliki C w tym projekcie;
- nowe `tests/Integration/Desktop/DesktopDpi/PaneFocusChecks.cs` i `VisualConsistencyChecks.cs`;
- nowy `tools/r02/test_source_text.py`.

**Nie edytuj** plików A i B.

1. **C1 · fokus panelu (UX-01).**
   - Panel główny (`primaryPaneContent`, `Workspaces/Panes/TerminalWindow.Panes.cs:22`) nie ma obrysu, a `WorkspacePaneView.UpdateBorder` (`:126`) daje Accent. Daj obu rodzajom paneli ten sam obrys aktywności.
   - Obrys musi mieć kontrast co najmniej 3:1 wobec sąsiedniego tła w każdym z ośmiu motywów (`ThemeColors.Contrast`). Jeśli Accent nie spełnia progu, użyj roli Focus.
   - Domyślna nazwa wyświetlana: gdy co najmniej dwa panele jednego ekranu mają tę samą etykietę powłoki bez nazwy użytkownika, dodaj „ · 2”, „ · 3” według kolejności w układzie. Tylko wyświetlanie, bez zapisu do migawki.
   - Pasek stanu (`Commands/TerminalWindow.InputBar.cs:75`) używa tej samej nazwy.
   - Testy: funkcja nazw w AL.Desktop.Tests. `PaneFocusChecks` sprawdza panel główny i dodatkowy, kontrast i zmianę fokusu klawiaturą w ośmiu motywach.
2. **C2 · rodzaj potwierdzenia (UX-20).**
   - Usuń rozpoznawanie po tekście z `Shell/Dialogs/ConfirmationDialog.cs:17`. Wprowadź `ConfirmationKind` z §4 i przekaż go we wszystkich 12 wywołaniach.
   - End terminal i Delete… są Destructive. Dla nich fokus jest na Cancel, przycisk zatwierdzenia nie jest domyślny, a kolor pochodzi z roli Danger.
   - Test: Destructive ze zmienioną etykietą zachowuje Cancel i brak domyślnego zatwierdzenia.
3. **C3 · role stanów (UX-08).**
   - Dodaj `TerminalTheme.IsLight` dla ośmiu motywów oraz role `Warning`, `Danger` i `OnDanger` w `ThemeColors`.
   - Usuń heurystykę `R+G+B > 3*128` i zakodowane kolory z `ConfirmationDialog.cs:19-20`, `Terminal/TerminalWindow.Theme.cs:57-59`, `Workspaces/Panes/PaneHeader.cs:131` i `Workspaces/Panes/PaneWorkspaceWindow.cs:48`.
   - Test: tekst Warning i Danger na Surface ma kontrast co najmniej 4,5:1 w ośmiu motywach.
4. **C4 · zaznaczenie list (UX-07).**
   - W `ApplyTheme` (`Terminal/TerminalWindow.Theme.cs`) ustaw na poziomie okna `SystemControlHighlightListAccentLowBrush`, `…MediumBrush`, `…HighBrush`, `SystemControlHighlightListLowBrush` i `…MediumBrush` z ról motywu, jak robi `Commands/CommandPalette.cs:55-58`. `CommandPalette.cs` zostaje bez zmian.
   - Dla osobnych okien użyj wspólnego miejsca w `Shell/AlWindow.cs`. Klasy pochodne `Window` sprawdź w CodeGraph. Okna z cudzych plików niedziedziczące po `AlWindow` zgłoś prowadzącemu.
   - Test DesktopDpi: zaznaczony wiersz Sessions i Layouts ma tło roli Selected, a nie akcent systemu, w ośmiu motywach.
5. **C5 · promienie (UX-05).**
   - Ustaw `CornerRadius` 0 w `Shell/Dialogs/AlDialogHost.cs:18`, `Shell/TerminalWindow.cs:206` i `Terminal/TerminalWindow.Theme.cs:97`.
   - Na poziomie okna ustaw zasoby Fluent `ControlCornerRadius` i `OverlayCornerRadius` na 0.
   - Dialog ma pasek nagłówka i linię 1 px zamiast karty.
   - Test w `VisualConsistencyChecks`: przejście drzewa wizualnego okna głównego, Settings, Resources i otwartego dialogu bez `CornerRadius > 0`. Ewentualne wyjątki, np. pasek przewijania, wymień jawnie.
6. **C6 · przyciski (UX-06).**
   - Przenieś `new Button` z plików C na `WorkspaceButtonStyle` z wariantami Primary, Secondary, Ghost i Danger. Dotyczy to m.in. `SettingsView`, `TerminalWindow.AlHome`, `WorkspaceToolHost`, `ResourceInspector`, `ResourceDisplay.ActionButton`, `OverviewTerminalRow`, `SessionOverviewView`, `AlWindow`, `ConfirmationDialog`, `PaneHeader`, `PaneWorkspaceWindow.AddButton`, `WorkspaceSnapshotDialog` i `BudgetNavigator`.
   - Dodaj w `WorkspaceButtonStyle` właściwość dołączoną z wariantem, żeby test mógł go odczytać. Stan Disabled pozostaje przezroczysty.
   - Pliki A (`Chrome.cs`, `TerminalSearchPanel.cs`, `Manager.cs`, `LayoutsView.cs`, `WorkspaceCatalogView.cs`, `BudgetWindow.cs`) zostaw. Ich listę z miejscami dołącz do raportu.
   - Test: każdy `Button` w Settings, Resources i dialogu Recovery ma wariant.
7. **C7 · teksty (A-06).**
   - Popraw `Shell/TerminalWindow.cs:108` („Â·” → „·”) i `:112` („â€¦” → „…”).
   - `tools/r02/test_source_text.py` sprawdza `src/**/*.cs`, `tests/**/*.cs` i `README.md` pod kątem sekwencji `Â` i `â€`, z pominięciem `AL/`, `artifacts/` i `bin/obj`.
8. **C8 · etykiety (UX-02, część).**
   - „Inspect session resources” zmień na „Inspect terminal resources” (`Commands/SelectionPalette.cs:24`). Stary tytuł zostaje aliasem wyszukiwania.
   - „No session attached” zmień na „No terminal attached” (`Shell/TerminalWindow.cs:114`).
   - Sondy i testy oczekujące starych napisów znajdź przez `rtk proxy rg` i zgłoś prowadzącemu. W plikach sond spoza A wolno zmienić wyłącznie te napisy.
   - Zmiany README wykonuje prowadzący.

**Odbiór C:**

- AL.Desktop.Tests, DesktopDpi i `tools/r02` przechodzą w Release;
- zrzuty z `AL_PALETTE_EVIDENCE` w ośmiu motywach przy 100% i 200% obejmują split z fokusem na panelu głównym i dodatkowym, dialog Rename, potwierdzenie End terminal, Settings i listę Sessions;
- brak heurystyki RGB i zakodowanych kolorów stanów w plikach C;
- `test_source_text.py` przechodzi.

## 6. Prowadzący

1. **Przed startem.** Zapisz `git status`, `git diff --stat` i kopię zmian roboczych w `F:\Build\AL\fix01-lead\baseline\`: `git diff > wip.diff` oraz kopie plików nieśledzonych z `Shell/Feedback/` i `ScreenOptionsMenu.cs`. To zabezpieczenie przed równoległą edycją tego samego drzewa. Przekaż wykonawcom §3, §4 i ich kartę.
2. **W trakcie, prace własne:**
   - Popraw dokumentację z PROJECT-REVIEW §7 po angielsku: README główny (wiersz 58) i README Desktop (wiersze 88, 119 oraz nazwy z C8). Historia pochodzi z hosta stronicowo, do 10 000 wierszy, a Find ma Earlier. Wklejanie jest wspólne we wszystkich panelach.
   - Krótko zdefiniuj w README Desktop pojęcia Session, Screen, Pane i Terminal.
   - Popraw TERMINAL-DAILY:24.
   - Usuń pusty `src/AL.Terminal/` (H-04).
   - Przekazuj zgłoszenia o cudzych plikach właścicielowi albo wykonuj je po zakończeniu jego karty.
3. **Przegląd każdego wątku.** Odczytaj diff wątku, sprawdź własność plików i SRP, powtórz jego testy na własnym buildzie i zweryfikuj, że nowe testy wykrywają błąd sprzed zmiany. Wady zwracaj wykonawcy z reprodukcją.
4. **Integracja.**
   - Przenieś pozostałe metody `async void` na `UiCommand` (lista z B5).
   - Dokończ migrację przycisków w plikach A z listy C6, jeżeli A zakończył pracę.
   - Zarejestruj brakujące próby.
5. **Pełna weryfikacja na F:.** Polecenia z [TERMINAL-DAILY-LUNA](TERMINAL-DAILY-LUNA.md#odbiór-przez-prowadzącego) z `$out = 'F:\Build\AL\fix01-lead'` oraz `TEMP` i `TMP` na `$out\tmp`:
   - Debug i Release 14/14;
   - `tools/r02` łącznie z nowym testem;
   - `node --test docs/mockups/tests/regression.cjs`;
   - `publish.py "$out/native" --tests --disable-build-servers`, `regression.py` 8/8 i `tests/Integration/WindowRecovery/run.py`.

   Przed publikacją sprawdź, że `publish.py` zapisuje tylko pod podanym katalogiem i `TEMP`. Jeżeli coś trafia pod `E:\Git\AL\artifacts`, wstrzymaj publikację i zgłoś blokadę użytkownikowi.
6. **Zamknięcie.**
   - Raport `docs/evidence/REVIEW-FIX-01/results.md` według szablonu z [roadmapy](../ROADMAP.md): wyniki per wątek, polecenia, ścieżki logów, SHA-256 paczki, NOT RUN z przyczyną, ryzyka i następny krok.
   - Zaktualizuj statusy zadań w PROJECT-REVIEW §8 i punkt wznowienia.
   - Zaproponuj użytkownikowi podział na commity (A, B, C, dokumentacja) i czekaj na zgodę.

## 7. Kryteria zamknięcia iteracji

- Zamknięte ustalenia: PROJECT-REVIEW §4 nr 1–8, A-01, A-02, A-03 (globalny handler i `UiCommand` w metodach `async void`), A-06, UX-01, UX-05, UX-07, UX-08, UX-20 i dryf z §7. UX-02 i UX-06 są zamknięte w zakresie opisanym w C8 i C6.
- Debug i Release 14/14, `tools/r02` bez błędów, makieta 6/6, Native AOT 8/8 i WindowRecovery PASS na jednej opisanej paczce.
- Każda zmiana zachowania ma test, który przy kodzie sprzed zmiany kończy się FAIL.
- Brak zmian w formacie przewodowym, migawkach i ustawieniach. Brak zapisów pod `artifacts/`.
- Niezamknięte punkty mają status PARTIAL lub BLOCKED z przyczyną i następną czynnością.
