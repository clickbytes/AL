# AL Terminal · pięć zadań dla Luny High

Plan wykonawczy, 20.12.2026. [Stan po pierwszej iteracji](../evidence/AVALONIA-SESSIONS/DailyTerminal/results.md) · [Cele i kryteria D0–D9](TERMINAL-DAILY.md) · [Odzyskiwanie](SESSION-CONTINUITY.md) · [Kontrakt R02](../adr/R02.md).

## Podział pracy

Pięć przydziałów, prowadzący i najwyżej trzech wykonawców równocześnie. Każdy wykonawca otrzymuje tę sekcję, swoją kartę i sekcję odbioru. Prowadzący przekazuje wynik poprzedniej bramki, ścieżki narzędzi i konkretny stan źródeł. Numer karty odpowiada liście użytkownika, kolejność startu wynika z zależności.

```mermaid
flowchart TD
    P["Prowadzący · zamrożenie wersji A i kontraktów"]
    P --> L2["L2 · sonda i pomiar A"]
    P --> L3["L3 · paleta i nawigacja"]
    P --> L5["L5 · odzyskiwanie"]
    L2 --> A{"A · powtarzalny pomiar bez zmian historii"}
    A --> L1["L1 · historia stronicowana"]
    L3 --> K{"K · ID akcji i testy nawigacji"}
    K --> L4["L4 · skróty i wygląd"]
    L1 --> B["Prowadzący · porównanie A/B samych zmian historii"]
    B --> I["Integracja pięciu zakresów"]
    L4 --> I
    L5 --> I
    I --> D9{"D9 · managed, Native AOT, DPI, restart i raport"}
```

1. **Start**. L2 dostaje odizolowaną kopię bieżących źródeł, łącznie z nowymi plikami. L3 i L5 mogą pracować równolegle. Nie budować A z katalogu, w którym trwa edycja. Sam HEAD nie zawiera całego stanu roboczego.
2. **Zmiana obsady**. Po zamknięciu L2 jej miejsce zajmuje L1. Po zamknięciu L3 jej miejsce zajmuje L4. L4 nie zaczyna od wymyślania własnych ID. Jeżeli L2 utknie na środowisku, prowadzący zachowuje wersję A wraz z sondą, a L1 może pracować w osobnej kopii. Porównanie pozostaje otwarte.
3. **Integracja**. B to dokładnie A z poprawkami L1. Dopiero C obejmuje pozostałe zmiany. Porównać A/B i powtórzyć próbę użytkową na C. Wspólne rejestracje testów w Program.cs, pliki projektu, dokumentację główną i decyzje o zmianach kontraktów scala prowadzący. Wyjątkiem jest wejście diagnostyczne aplikacji przypisane L2.

### Reguły dla wszystkich

- Pracuj w głównym repozytorium. Pomijaj zagnieżdżone `AL/` i wygenerowane `artifacts/`. Prefiks `D/` oznacza `src/Apps/AL.Desktop/`, `U/` oznacza `tests/Unit/Apps/AL.Desktop.Tests/`, `I/` oznacza `tests/Integration/Desktop/DesktopDpi/`. Nazwy oznaczone „nowy” to propozycje, pozostałe są kotwicami w aktualnym kodzie.
- Używaj RTK od pierwszej komendy. Przy istniejącym indeksie zacznij od CodeGraph z nazwami ze swojej karty. Sprawdź wywołujących przed zmianą sygnatury. Nie indeksuj nowego repozytorium. Nie modyfikuj innych przydziałów, nie cofaj cudzych zmian, nie wykonuj commitów ani push.
- Wykonuj podpunkty po kolei. Po każdym oddaj mały, kompilowalny fragment i przykład błędu, który wykryje jego test. Jeśli zmiana wymaga pliku innego wykonawcy, zgłoś prowadzącemu potrzebną sygnaturę i miejsce wywołania. Nie twórz drugiej ścieżki wykonania.
- Zachowaj SOLID i SRP. Tekst widoczny dla człowieka trzymaj w zasobach danej funkcji. Identyfikatory poleceń, pola JSON, nazwy automatyzacji i nazwy operacji IPC pozostają niezależne od języka. Zadbaj o liczbę mnogą, format liczb i skróty klawiaturowe. Testuj dłuższe etykiety. Wartości graniczne mają nazwę, jednostkę i właściciela. Nie przenoś wszystkich liczb do globalnego Constants.cs.
- Prowadzący przed startem ustala wspólną lokalizację zasobów UI, angielski fallback i próbę publikacji AOT. Każda karta dostaje osobny plik zasobów. W `D/Shell/Dialogs/ConfirmationDialog.cs` prowadzący zastępuje rozpoznawanie `End terminal` i prefiksu `Delete ` jawnym rodzajem operacji przekazywanym przez wywołujących. Test ze zmienionym napisem ma zachować Cancel jako bezpieczny wybór i brak domyślnego zatwierdzenia akcji destrukcyjnej. To osobny fragment C, poza pomiarem A/B.

### Wspólne bramki jakości

| Temat | Wymaganie dla każdego zadania |
|---|---|
| Wydajność | Przed optymalizacją wskaż konkretną miarę, bazę i kryterium. Mierz CPU, alokacje, kolejkę, pamięć, IPC i czas widoczny użytkownikowi osobno. Pokaż koszt spoczynkowy i szczyt. Nie wprowadzaj cache bez właściciela, ograniczenia i reguły unieważnienia. |
| Stałe i limity | Liczba wyraża nazwany limit, pojemność, timeout, DPI, rozmiar lub testowy przypadek. Stałą trzymaj przy odpowiedzialnym komponencie. Uwzględnij jednostkę oraz źródło limitu. Reguły R02 i formaty danych nie wynikają ze stylu kodu. |
| Tekst | Nazwy kategorii, etykiety, powody blokady, komunikaty, tytuły i opisy użytkownika należą do zasobów języka interfejsu. Nazwa operacji, ID akcji, nazwa protokołu, klucz JSON, marker sondy i stabilny token automatyzacji są kontraktami. Nie tłumacz ich. Nie używaj tekstu przycisku do rozpoznania działania ani uprawnień. |
| Kontrakty | Zmiana wire format, snapshotu, ustawień, CLI sondy albo rejestru akcji ma opisaną wersję i zachowanie wstecz. Zapis ma czytelny błąd dla nowszej nieznanej wersji. Brak własności lub niepełne dane nie przyznają automatycznie operacji zapisu. |
| Asynchroniczność | Każdy dialog, clipboard, host, plik lub zapytanie ma anulowanie i ponowną kontrolę właściciela oraz celu przed skutkiem. Rozłączenie w połowie jest stanem testowanym. Stare odczyty nie nadpisują aktywniejszych nowych. |
| Dostępność | Operacje dostępne myszą są dostępne z klawiatury, z nazwą AutomationProperties, czytelnym fokusem i powodem wyłączenia. Esc zamyka najwyższą warstwę. Sygnał stanu nie polega wyłącznie na barwie. |
| Utrzymanie | SRP i kierunek zależności pozostają widoczne. Nie twórz globalnego worka stałych ani singletonowego worka stanu. Nie dodawaj warstwy abstrakcji, jeśli ma tylko jednego konsumenta. Nowy interfejs uzasadnij realną granicą hosta, trwałości lub testu. |
| Ślad dowodowy | Każda liczba w raporcie wskazuje polecenie, artefakt, wersję, środowisko i liczbę próbek. Rozróżnij PASS, FAIL i NOT RUN. Zrzuty dołączaj tylko bez zawartości prywatnych sesji. |

Przed szerokim wyciąganiem tekstu wykonawca sprawdza istniejący mechanizm zasobów w Avalonia i Native AOT. W tej chwili nie ma ustalonego kontraktu zasobów dla nowych ekranów. Preferowany jest plik resx per funkcja z neutralnym językiem angielskim i culture fallback, jeżeli działa w zamkniętym pakiecie. Prowadzący zapisuje decyzję i próbuje ją na małym opublikowanym Desktop, zanim zleci masową migrację wszystkich tekstów.

## L1 · historia terminala i wyszukiwanie

**Cel użytkowy**. Wrócić do błędu z początku długiego buildu w trakcie dopisywania logu. Nie zatrzymać wejścia ani śledzenia wyjścia. Właściciel tej karty odpowiada za pionową ścieżkę od silnika do widoku. Wdrażać w czterech oddzielnych krokach.

**Start CodeGraph** · `TerminalScreen ReadHistory TerminalSession OwnedSession SessionDirectory SessionClient FollowAsync TerminalFrame TerminalView TerminalSearch`.

1. **L1a · dowód poprawnego zbierania wierszy**. W `src/Terminal/AL.Terminal/Sessions/TerminalScreen.cs` sprawdź Feed, Resize, ReadHistory i Snapshot. Dziś silnik utrzymuje 100 wierszy i buforuje ich tekst do kolejnej zmiany. W osobnej klasie `HistoryBuffer` (nowa) przetestuj dopisanie, rotację, limit pamięci oraz epokę bufora. Sprawdź, czy silnik udostępnia usuwane wiersze lub większą historię z dostępem do zakresu. Próba jednego Feed z ponad 100 liniami musi zachować początek w ramach nowego limitu. Porównywanie kolejnych końcowych ramek gubi dane. Jeżeli brak poprawnego źródła linii, pokaż minimalny przypadek i decyzję o zmianie adaptera przed L1b.
2. **L1b · odczyt na żądanie**. Kotwice `src/Sessions/AL.Session.Contracts/Protocol/SessionTypes.cs`, `Frames/TerminalFrame.cs` w tym projekcie, `src/Sessions/AL.Session.Transport/{ProtocolJson,Wire}.cs`, `src/Apps/AL.SessionHost/Sessions/{SessionDirectory,OwnedSession}.cs`, `src/Sessions/AL.Session.Client/SessionClient.cs`. Zachowaj read/follow z ostatnimi 100 wierszami i pułap odpowiedzi 8 MiB. Nie powiększaj każdej ramki. Zaproponuj wersjonowaną możliwość odczytu strony. Żądanie identyfikuje terminal, epokę, pozycję i liczbę wierszy. Odpowiedź zawiera zakres, dane, granice retencji i jawny stan wyparcia. Starszy host pozostaje przy bieżącej historii. Sprawdź autoryzację czytelnika, anulowanie, rozmiar po serializacji i brak blokowania follow. Zmianę R02 zatwierdza prowadzący po próbie zgodności.
3. **L1c · Desktop**. W `D/Terminal/TerminalView.cs` punkty wejścia to Show, Scroll, HighlightSearch, SelectLoadedText i CopySelectionAsync. Dodaj osobny model stron. Zakotwicz widok i zaznaczenie w numerach wierszy, ogranicz bufor stron, anuluj odczyt po zmianie panelu. Nowe wyjście nie przesuwa czytanej linii. Scroll to bottom wznawia śledzenie. Alternate screen pozostaje oddzielny.
4. **L1d · tekst**. W `D/Terminal/Search/{TerminalSearch,TerminalSearchPanel}.cs` dodaj wyszukiwanie etapowe z anulowaniem, w `D/Terminal/TerminalGrid.cs` zweryfikuj kopiowanie między stronami. Nie sklejaj twardych końców wierszy. Nie oznaczaj wyszukiwania jako kompletnego, gdy brakuje strony lub informacji o zawinięciu.

**Odbiór**. Rozszerz `tests/Unit/Terminal/AL.Terminal.Tests/HistoryChecks.cs`, `U/TerminalSearchChecks.cs` i `I/PaneFeedbackChecks.cs`. Dla profilu próbnego 10 000 wierszy odnajdź wiersz 25 po 9000 liniach. Następnie wymuś wyparcie, sprawdź powtarzające się identyczne linie, CJK, resize, reconnect, ukryte znaki, przerwany odczyt i dwóch czytelników. Raportuj koszty 100/1000/10 000 dla 1 i 8 terminali. Bez automatycznego archiwizowania na dysku. Oddaj zmianę L1 i parametry retencji do porównania B.

## L2 · responsywność pod obciążeniem

**Cel użytkowy**. Podczas długiego `ls` lub buildu w pierwszym panelu można pisać w drugim. Pomiary historii z poprzedniej iteracji nie mierzyły tego opóźnienia.

**Start CodeGraph** · `PerformanceProbe ListingProbe DesktopProbe PerfDrawn TerminalView DispatchInputAsync`.

1. **L2a**. W `D/Program.cs` obok `--perf listing` dodaj wyłącznie do laboratorium tryb `--perf contention <report>`. Wzoruj się na `D/Diagnostics/PerformanceProbe.cs` i `ListingProbe.cs`. Utwórz `D/Diagnostics/ContentionProbe.cs` (nowy). Nie zmieniaj produkcyjnego renderera ani budżetów. Wykorzystaj istniejący PerfDrawn. Sonda ma używać osobnego hosta testowego i widocznych paneli.
2. **L2b**. Proces echo zwraca jednoznaczne, numerowane znaczniki różne od lokalnego echa klawiszy. Mierz od wysłania wejścia do pierwszego narysowania odpowiedzi zawierającej dany numer. Rozdziel pierwsze wyjście i koniec polecenia. Użyj tego samego zegara monotonicznego. Braki, duplikaty, czas oczekiwania i błędy zapisuj osobno. Nie loguj treści rzeczywistych sesji.
3. **L2c**. Dodaj runner i agregację w nowych plikach pod `tools/r02/Measurements/`. Zachowaj surowe próbki i parametry powtórzenia. Najpierw wariant bez obciążenia, potem 2 i 4 panele, log z ANSI i CR, PowerShell NoProfile, katalog 800/8000 plików, osobno powolny czytelnik. Stałe DPI, siatka, wersje, CPU, pamięć i polityka limitów. Oddziel start zimny od rozgrzanego.
4. **L2d**. Oddaj prowadzącemu odtwarzalny wariant A, polecenie uruchomienia B i test agregacji na syntetycznych próbkach z brakami i duplikatami. Prowadzący powtarza serię po L1 bez innych zmian. Nie deklaruj poprawy na podstawie samego CPU Desktop.

**Odbiór**. Minimum 200 znaków na wariant, mediana, p95, maksimum i licznik utraconych znaków. Proponowane cele p95 poniżej 50 ms bez obciążenia i 100 ms podczas zalewu, zero braków i duplikatów. Dla czasu całych poleceń 30 par A/B ze zmienną kolejnością. Niespełniony próg jest wynikiem pomiaru. Nie usuwaj wolnych prób. Oddaj hipotezę o wąskim gardle i najmniejszy eksperyment, który ją rozstrzygnie.

## L3 · paleta i nawigacja między panelami

**Cel użytkowy**. Po wpisaniu „focus right” użytkownik trafia do panelu po prawej. Powiększenie panelu i powrót zachowują oryginalny podział. Przeniesienie fokusu nie przejmuje prawa do pisania.

**Start CodeGraph** · `WorkspaceCommand PaletteState PanePalette WorkspaceLayout ActivateWorkspacePane ShowPaneLayout CommandTarget`.

1. **L3a**. W `D/Commands/PaletteState.cs` zachowaj tożsamość operacja + cel + wariant. W nowym katalogu identyfikatorów akcji uzgodnij z L4 stałe dla istniejących `terminal.find`, `terminal.copy`, `terminal.paste`, `terminal.selectAll`, `terminal.bottom` i nowych akcji kierunkowych. Dla skrótów stosuj klucz operacji i wariantu bez GUID. W `D/Commands/CommandPalette.cs` oddziel widoczną nazwę kategorii od enum.ToString. Nie przenoś ID do tłumaczeń.
2. **L3b**. W `D/Workspaces/Screens/WorkspaceLayout.cs` wykorzystaj drzewo WorkspaceSplit i WorkspacePane. W nowej czystej klasie oblicz prostokąty na podstawie osi i FirstPercent. Kandydat leży w wybranym kierunku. Preferuj wspólną krawędź, potem większe przejście w osi poprzecznej, mniejszą odległość środków i kolejność w drzewie. Brak sąsiada daje powód blokady.
3. **L3c**. Rejestruj Focus left/right/up/down, Zoom/Restore pane i Equalize splits w `D/Commands/PanePalette.cs` oraz `TerminalWindow.Commands.cs`. Użyj CaptureCommandTarget i sprawdź, czy wskazany panel nadal istnieje w aktualnym układzie. Wywołuj `ActivateWorkspacePane` z `D/Workspaces/Screens/TerminalWindow.Screens.cs`. W `D/Workspaces/Panes/TerminalWindow.Panes.cs` menu i paleta współdzielą wykonanie. Skróty L4 wywołują ten sam kod.
4. **L3d**. Zoom panelu dotyczy widoku bieżącego ekranu. Nie nadpisuj drzewa zapisywanego przez L5. Istniejące Maximize screen dotyczy podziału ekranów. Określ kolejność wyjścia z obu trybów. Dla Equalize splits ustaw podziały lokalnie na 50/50 i nazwij to w opisie. Zmiana ma być pojedynczą operacją układu.

**Odbiór**. `U/WorkspaceLayoutChecks.cs`, `U/PaletteChecks.cs`, `I/WorkspaceInteractionChecks.cs`. Przypadki 1/2/4 paneli, nieregularne T, zmienione proporcje, małe okno, obserwator, usunięcie celu po otwarciu palety, powrót po Zoom, kolizja nazw i zmiana języka. Oddaj L4 listę kluczy, metodę wywołania i powody blokady. Nie edytuj preferencji ani mapowania klawiatury.

## L4 · personalizacja i skróty

**Cel użytkowy**. W Settings da się zmienić gęstość, font terminala i skróty, sprawdzić konflikt, anulować podgląd i przywrócić domyślne wartości jednej sekcji.

**Start CodeGraph** · `DesktopPreferences DesktopPreferencesStore ShortcutSelection SettingsPresenter SettingsView WorkspaceShortcuts ThemeColors`. Wymagany wynik K od L3.

1. **L4a**. W `D/Settings/DesktopPreferences.cs` i `DesktopPreferencesStore.cs` zachowaj odczyt istniejącego formatu v1, domyślne Ctrl+Shift+Space i Ctrl+Shift+P oraz możliwość wyłączenia skrótu. Użyj ReadDocument i Update. Brak nowego pola oznacza wartość domyślną. Nie nadpisuj nieznanej nowszej wersji ani zmian drugiego okna.
2. **L4b**. W `D/Settings/ShortcutSelection.cs`, `D/Commands/WorkspaceShortcuts.cs` i `TerminalWindow.AlcShortcuts.cs` dodaj walidowaną mapę klawiszy do akcji L3. Sprawdzaj konflikty po normalizacji modyfikatorów. Dialog i paleta mają pierwszeństwo. Chroń Ctrl+C bez zaznaczenia, AltGr, IME oraz sekwencje aplikacji TUI. Przy konflikcie pokaż obie akcje i nie zapisuj zmiany. Prowadzący łączy mapę z podpowiedziami w plikach L3.
3. **L4c**. W `D/Settings/{SettingsPresenter,SettingsView,TerminalWindow.Settings}.cs` dodaj filtrowanie po nazwie i kombinacji, zmianę, wyłączenie i reset sekcji. W `D/Workspaces/WorkspaceStyle.cs` zdefiniuj nazwane metryki Compact i Comfortable z planu D2. Zachowaj Compact jako domyślny. Zmiana fontu terminala jest osobna. Korzystaj z istniejących dozwolonych rozmiarów i mechanizmu resize, bez zmian w TerminalView L1.
4. **L4d**. W `D/Terminal/{ThemeColors,TerminalWindow.Theme}.cs` sprawdź rzeczywisty kontrast podpowiedzi pola w Arctic i Paper, w tym przezroczystość szablonu. Porównaj z [Arctic](../evidence/AVALONIA-SESSIONS/DailyTerminal/Arctic.png). Podgląd i Esc nie utrwalają zmian. Nie zmieniaj jawnych kolorów SGR aplikacji.

**Odbiór**. `U/DesktopPreferencesChecks.cs`, `U/ThemeColorChecks.cs` i nowy zestaw w DesktopDpi. Odczyt v1, błędny plik, powtórny start, konflikt, reset jednej sekcji, niezależne okna. Osiem motywów, dwa warianty gęstości, 100/125/150/200% DPI, długa etykieta. Sprawdź, że zmieniony skrót działa i jest identycznie opisany w palecie.

## L5 · przywrócenie środowiska po restarcie

**Cel użytkowy**. AL wraca do ostatniego projektu z właściwymi oknami, ekranami, proporcjami, katalogami i fokusem. Rozróżnia ponowne podłączenie do procesu od uruchomienia nowej powłoki po restarcie OS.

**Start CodeGraph** · `WorkspaceStartup LastWorkspaceMarker WindowSnapshotWriter WorkspaceSaveQueue WindowRestorePlanner WorkspaceRestoreCoordinator ScreenProfileRecovery`.

1. **L5a**. W `D/Shell/TerminalWindow.Startup.cs` i `D/Workspaces/Startup/{WorkspaceStartup,LastWorkspaceMarker}.cs` opisz w teście decyzje Disabled, NoHistory, Resume, Recover. Zweryfikuj spójność markera i ostatniej poprawnej migawki. Nie zapisuj pustego okna podczas rozruchu nad ostatnim dobrym stanem.
2. **L5b**. W `D/Workspaces/Snapshots/{WindowSnapshotWriter,WorkspaceSaveQueue,WindowSnapshotMap}.cs` sprawdź trwałość aktywnego ekranu, panelu, drzewa proporcji, nazw, profilu i potwierdzonych katalogów. Kolejka obsługuje równoczesne zamknięcie okien. Najpierw sprawdź możliwości obecnego formatu. Przy koniecznej migracji użyj `src/Features/AL.Workspaces/Snapshots/` oraz `Persistence/Sqlite/WorkspaceSnapshotStore.cs` i zachowaj odczyt starych zapisów.
3. **L5c**. W `WindowRestorePlanner.Plan/ResumeAsync`, `WorkspaceRestoreCoordinator.OpenAsync` i `D/Sessions/Recovery/{ScreenProfileRecovery,SavedProfileLauncher}.cs` rozstrzygnij każdy terminal osobno. Żywy zgodny host → podłączenie. Aktywny obcy writer → obserwacja. Starszy działający host → wskazanie pasującego klienta. Potwierdzona utrata procesu → świeża powłoka zgodnie z polityką. Brak odpowiedzi pozostaje stanem niepewnym. Widoki współdzielące ten sam terminal nie mogą stworzyć kilku procesów.
4. **L5d**. Niedostępny katalog lub profil wymaga naprawy jednego panelu. Nie odtwarzaj poleceń, poświadczeń, tekstu terminala ani rozmów Codex/Claude przez symulowanie wpisywania. Prawdziwe wznowienie rozmów pozostaje osobną bramką dostawcy. Nie kasuj starych sesji podczas aktualizacji.

**Odbiór**. `U/WorkspaceStartupChecks.cs`, `U/RecoveryProfileChecks.cs`, `tests/Unit/Features/AL.Workspaces.Tests/SqliteFailureChecks.cs` i `tests/Integration/WindowRecovery/`. Scenariusz dwóch sesji, dwóch okien, trzech ekranów, podziału 70/30 i obserwatora. Zapisz oczekiwane oraz rzeczywiste ID hostów, terminali i liczbę procesów. Powtórz po zamknięciu GUI, zmianie wersji, utracie hosta, awarii zapisu i rzeczywistym restarcie jednorazowej maszyny testowej. Nie restartuj komputera użytkownika. Próba bez restartu OS nie zamyka tej bramki.

## Odbiór przez prowadzącego

Wykonawcy dostarczają testy wraz z kodem. Prowadzący wykonuje końcową regresję na zintegrowanej wersji. Na początku ustawia `$core` i `$modules` według [README](../../README.md#build-from-source), `$out` jako nowy, prywatny katalog na dysku z wolnym miejscem. Polecenia PowerShell z katalogu głównego.

```powershell
rtk proxy git -c core.whitespace=cr-at-eol diff --check
foreach ($config in 'Debug','Release') {
    $build = Join-Path $out $config
    rtk proxy dotnet build AL.slnx -c $config --artifacts-path $build "-p:CorePath=$core" "-p:ModuleAppsRoot=$modules"
    if ($LASTEXITCODE) { throw "Build failed $config" }
    $projects = @(Get-ChildItem "$build/bin" -Directory -Filter '*.Tests')
    if ($projects.Count -ne 13) { throw "Check the managed test inventory" }
    foreach ($name in $projects.Name + @('DesktopDpi')) {
        $exe = @(Get-ChildItem "$build/bin/$name/*/$name.exe")
        if ($exe.Count -ne 1) { throw "Ambiguous or missing executable $name" }
        rtk proxy $exe[0].FullName
        if ($LASTEXITCODE) { throw "Failed $config $name" }
    }
}
rtk proxy python -B -m unittest discover -s tools/r02
if ($LASTEXITCODE) { throw 'Tool tests failed' }
rtk proxy python -B tools/r02/publish.py "$out/native" --tests --disable-build-servers
if ($LASTEXITCODE) { throw 'Native publish failed' }
rtk proxy python -B tools/r02/regression.py "$out/native" "$out/regression"
if ($LASTEXITCODE) { throw 'Native regression failed' }
rtk proxy python -B tests/Integration/WindowRecovery/run.py "$out/native/lab"
if ($LASTEXITCODE) { throw 'Window recovery failed' }
```

Oddzielnie uruchomić `AL.Terminal.Tests.exe history-probe`, sondę L2, zgodność starszego hosta i rzeczywisty restart L5. Użyć izolowanych instancji, bez dostępu do danych sesji użytkownika. Zmiany silnika, wydajność, wygląd i odzyskiwanie mają osobne decyzje. Każdy agent kończy raportem z nazwą karty, zmienionymi plikami, sposobem odtworzenia, wynikami PASS/FAIL/NOT RUN, ryzykiem i następnym krokiem. Prowadzący aktualizuje raport i punkt wznowienia po sprawdzeniu dowodów.

## Punkt wznowienia · 20.12.2026

Końcowy zapis prac i wyników L1–L5 znajduje się w [raporcie iteracji](../evidence/AVALONIA-SESSIONS/DailyTerminal/results.md). Najważniejsze dalsze zadania to pojedynczy właściciel odzyskiwania terminala między oknami, dziedziczenie fontu przez okna odłączone oraz pomiar prawdziwego dużego katalogu PowerShell. Pełny restart Windows i wznowienie rozmów agentów pozostają poza aktualnie potwierdzonym zachowaniem.
