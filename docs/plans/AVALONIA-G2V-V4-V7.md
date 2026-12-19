# G2V · graf wykonania V4–V7 w Avalonia

[Mapa V0–V7](AVALONIA-G2V.md) · [Ostatni odbiór V3](../evidence/AVALONIA-G2V/results.md) · [Reguły walidacji](../VALIDATION.md) · [Makieta](../mockups/README.md)

**Stan 19.12.2026.** [V7](../evidence/AVALONIA-G2V/V7/results.md) przeszło regresję Windows. Pozostaje ręczna weryfikacja sprzętowa. Następny prototyp obejmuje [pełną sesję i dwa poziomy podziału](AVALONIA-SESSIONS.md).

**Założenia przed V4.0.** V3 przeszło osiem prób Windows Native AOT i WindowRecovery. Obrazy V3 obejmują start, jedną sesję i podział. Przed zmianami trzeba jeszcze złapać wygląd otwartych narzędzi. Wybieramy natywne kontrolki Avalonia w C#, aktualny host i publikację Native AOT. JS jest referencją interakcji i wyglądu. Bez WebView, uruchamiania JS w produkcie ani kopiowania symulowanych pomiarów.

## Graf zależności

```mermaid
flowchart TD
  V3["V3 · działająca rama i panele"] --> P4["V4.0 · L · referencje, fokus i kontrakty"]
  P4 --> A4["V4.A · paleta"]
  P4 --> B4["V4.B · Commands"]
  P4 --> C4["V4.C · Find"]
  A4 --> M4["V4.L · integracja klawiatury i celu wejścia"]
  B4 --> M4
  C4 --> M4
  M4 --> G4{"V4.OK · brak wejścia do złej sesji?"}
  G4 -->|tak| P5["V5.0 · L · dokowanie i rama kart narzędzi"]
  P5 --> A5["V5.A · lista sesji"]
  P5 --> B5["V5.B · inspektor i odczyt zasobów"]
  P5 --> C5["V5.C · karta Resources i kontrola CPU"]
  B5 --> M5["V5.L · wspólne dane i autoryzacja"]
  C5 --> M5
  A5 --> M5
  M5 --> G5{"V5.OK · aktualny cel, dane i uprawnienia?"}
  G5 -->|tak| P6["V6.0 · L · nawigacja i cykl życia kart"]
  P6 --> A6["V6.A · Settings"]
  P6 --> B6["V6.B · Layouts"]
  P6 --> C6["V6.C · testy przejść i trwałości"]
  A6 --> M6["V6.L · integracja i zachowanie sesji"]
  B6 --> M6
  C6 --> M6
  M6 --> G6{"V6.OK · zapis i powrót bez utraty stanu?"}
  G6 -->|tak| P7["V7.0 · L · jeden kandydat i pełna regresja"]
  P7 --> A7["V7.A · porównanie obrazów"]
  P7 --> B7["V7.B · klawiatura, mysz, DPI"]
  P7 --> C7["V7.C · host, izolacja, odtworzenie"]
  A7 --> M7["V7.L · przegląd dowodów"]
  B7 --> M7
  C7 --> M7
  M7 --> G7{"V7.OK · macierz kompletna?"}
  G7 -->|tak| END["Raport zgodności i punkt wznowienia"]
  G4 -->|błąd| X["L · reprodukcja i zwrot do właściciela"]
  G5 -->|błąd| X
  G6 -->|błąd| X
  G7 -->|błąd| X
  G7 -->|brak środowiska| HOLD["Częściowy odbiór z listą brakujących prób"]
```

X kończy bieżącą próbę. Otwórz ponownie odpowiedni węzeł, dodaj test odtwarzający usterkę i powtórz integrację od najwcześniejszej naruszonej bramki. Zmiana binariów unieważnia odbiór kandydata. Symbole V4.OK–V7.OK dotyczą wyglądu G2V, nie zastępują bramek wydawniczych G3/G4.

## Pakiet przekazywany każdemu agentowi

L to prowadzący. A, B i C to trzy miejsca dla wykonawców w danej fali. L wysyła każdemu poniższy kontekst, jego sekcję, ustalenia z kroku .0, polecenia testowe i ostatni raport. Samo odesłanie do planu nie wystarcza. Przed następną falą L zbiera zmiany i kończy poprzednie przydziały.

- Katalog główny to repo AL. D oznacza `src/AL.Desktop/`, T oznacza `tests/Unit/AL.Desktop.Tests/`, J oznacza `docs/mockups/js/views/`, CSS oznacza `docs/mockups/css/`. Pomijaj zagnieżdżone `AL/`. Nazwy w sekcjach D i T bez rozszerzenia oznaczają pliki .cs. Znak + wskazuje proponowany nowy plik. Symbole po kropce w opisie wskazują metody.
- L podaje identyfikator paczki, motyw, rozmiar, ścieżki do obu obrazów bazowych, stan niezacommitowanych zmian, znane ograniczenia i konkretne sygnatury callbacków po kroku .0. Przekazuje też gotową sekwencję odtworzenia widoku. Każdy wykonawca edytuje wyłącznie swój wykaz. Brakujący wspólny symbol zgłasza do L.
- Pierwsze sprawdzenie to `rtk proxy codegraph status` przy istniejącym indeksie i `rtk proxy codegraph explore "Symbole z przydziału"`. Przed zmianą publicznego kontraktu użyj `rtk proxy codegraph callers NazwaMetody`. Synchronizację nieaktualnego indeksu wykonuje L. Ścieżki poniżej są rozstrzygające przy zdublowanych wynikach.
- Wspólne pliki L w D to `TerminalWindow`, `TerminalWindow.Layout`, `TerminalWindow.Commands`, `TerminalWindow.InputBar`, `TerminalWindow.Chrome`, `WorkspaceStyle`, `PreviewProbe` i rejestracja testów w T/Program. L odpowiada za kompozycję, cykl życia, skróty globalne i uruchomienia na wspólnym katalogu bin/obj. Agent może przygotować osobną klasę testową oraz instrukcję wywołania. L rejestruje ją i potwierdza, że rzeczywiście wystartowała.
- Kontrolka wyświetla stan i zgłasza zamiar. Właściciel okna wybiera aktywny widok, kontroler i terminal. Decyzję o zapisie potwierdza host. Bez statycznego stanu między oknami, dodatkowego parsera ALC, odpytywania z renderera i nowych zależności do refleksji. Używaj WorkspaceStyle, TerminalTheme, nazw automatyzacji i angielskich etykiet. Zachowaj istniejące identyfikatory używane przez próby.
- Zwrot od agenta zawiera listę plików i symboli, sposób wpięcia, wynik i wyjście każdej wykonanej komendy, scenariusz negatywny, zrzut lub ścieżkę do próby, ograniczenia i następną potrzebną decyzję. L czyta różnice, sam odtwarza przypadek ryzyka oraz zleca innej osobie przegląd A→B, B→C, C→A bez edycji. Niewykonane próby pozostają otwarte.

## V4 · paleta, Commands i Find

**V4.0 · L.** Zrób trzy pary obrazów w Carbon. Otwórz paletę z paska, Commands ze stopki i Find przez Ctrl+Shift+F. Powtórz w prawym panelu przy dwóch identycznych nazwach powłoki. W D/TerminalWindow.Layout.Layout dziś `workspace, palette, alcPanel, search` są rodzeństwem w Grid. D/TerminalWindow.Commands.WorkspaceKeyDown rozdziela skróty. Ustal jeden aktywny edytor i zapisz element, który otrzyma fokus po zamknięciu. Zmiana aktywnego widoku unieważnia stary cel. Ustal identyfikatory automatyzacji przed podziałem.

### V4.A · paleta

- **Edycja** D/CommandPalette, T/+CommandPaletteChecks. **Odczyt** D/TerminalWindow.Commands.TogglePalette i Commands(), D/TerminalWindow.AlcShortcuts, J/palette.js i CSS/shell.css od `#palette`.
- Poprowadź Open → Filter → HandleAsync → RunAsync lub Dismiss. Szerokość do 520 DIP, margines boczny minimum 8, odstęp od góry 28, pole 28. Lista przewijana, nazwa i skrót, widoczny wybór, pusty wynik, pełna nazwa dostępna po obcięciu. Zachowaj dynamiczne skróty i źródło WorkspaceCommand. Pokaż tylko dostępne akcje lub jawny powód blokady.
- Przekaż L wybór akcji i zdarzenie zamknięcia. Zamknięcie palety przed otwarciem Commands nie może przejąć fokusu nowego pola. Sprawdź filtr, pusty Enter, strzałki, kliknięcie, dwukrotne Enter podczas oczekiwania, Escape i przywrócenie fokusu. Dowód D1 i obraz `palette`.

### V4.B · Commands

- **Edycja** D/CommandsPanel, D/TerminalWindow.Alc, T/+CommandsPanelChecks. **Odczyt** D/TerminalWindow.InputBar.ShowInputDestination, D/PreviewProbe.CheckAlcAsync, J/composer.js, J/commands.js, CSS/composer.css, `docs/mockups/js/app/catalogue.js`.
- Oprzyj układ na Open, RefreshScope, RefreshSuggestions, Recall, Preview i ExecuteAsync. Panel nad stopką do 56% wysokości okna, wpis i przycisk 26 DIP, sugestie 20 DIP, przewijany opis kroków. W wąskim oknie zachowaj cel, tekst i wykonanie. Dopasuj klawisze do aktualnej obsługi HandleAsync. Akceptacja sugestii nie wykonuje polecenia.
- W OpenAlc i AlcTarget zachowaj widok, rewizję i SessionTarget. Odrzuć spóźniony podgląd po edycji, zamknięciu, przełączeniu lub zmianie writera. Przed wykonaniem sprawdź ponownie uprawnienia, zablokuj podwójne wysłanie, pokaż błąd bez utraty tekstu. L otrzymuje stan widoczności i wynik operacji do stopki.
- Dowód D1+D2, obrazy `commands-preview` i `commands-denied`. Zmień panel po podglądzie, spróbuj zatwierdzić i potwierdź brak zmiany w obu sesjach. Zachowaj historię i ograniczenia istniejącego ALC.

### V4.C · Find

- **Edycja** D/TerminalSearchPanel, T/TerminalSearchChecks. **Odczyt** D/TerminalSearch, D/TerminalView, J/finder.js, CSS/panes.css od `.find`. Modyfikację silnika wyszukiwania zgłoś oddzielnie, jeśli test wykaże błąd.
- Open wiąże aktywny TerminalView. Przekaż L wymagania dotyczące kotwiczenia w prawym górnym rogu właściwego panelu. Pole 180 DIP i licznik 64 DIP mogą się zwężać. Zachowaj nawigację w obie strony i wskaźnik braku trafień. FrameChanged odświeża tylko bieżący widok. Dismiss odpina subskrypcje i usuwa własne wyróżnienie.
- Dowód D1 i obraz `find-right`. Przetestuj polskie znaki, pusty tekst, zmianę ramki, następny i poprzedni wynik, zamknięcie panelu podczas wyszukiwania, ponowne otwarcie w drugim panelu. Stara ramka nie może zmienić nowego licznika.

**V4.L → V4.OK.** L spina Layout, WorkspaceKeyDown, RefreshInputTarget i BuildInputBar. Uzupełnia PreviewProbe.CheckAlcAsync oraz CheckWorkspaceAsync. Mierzy kolumny i wiersze PTY przed otwarciem, w trakcie nakładki i po zamknięciu. Sprawdza brak wysłania wpisanego tekstu, Enter i Escape do obu powłok, poprawne działanie następnego zwykłego znaku oraz PID w stopce. Weryfikuje przywrócenie fokusu także bez sesji. Przejście wymaga D1, D2, D4 i pełnego R na wspólnej paczce oraz oceny obrazów.

## V5 · sesje, inspektor i Resources

**V5.0 · L.** W D/TerminalWindow.Layout oddziel obszar pracy od bocznych kolumn i nakładek. CSS/shell.css definiuje 216 DIP z lewej, 232 z prawej. Do 760 DIP włącznie przejdź na nakładki o szerokości min(260 DIP, 85% obszaru pracy). Zaproponowana reguła dla kolizji to jedna otwarta nakładka boczna naraz. Zachowaj wybór użytkownika po poszerzeniu. W D/+WorkspaceToolHost przygotuj miejsce na kartę Resources obok żywych sesji. Zmiana karty nie może odłączyć kontrolera, zerować rozmiaru PTY ani wytworzyć sztucznej sesji.

L publikuje sygnatury w D/+ResourceViewState przed startem B i C. Proponowany kontrakt obejmuje klucz odczytu (generacja hosta, identyfikator widoku i sesji, numer żądania), stan ładowania, TerminalResourceSnapshot lub błąd, możliwość zapisu i powód blokady. Osobno przekazuje operacje odświeżenia i zatwierdzenia wartości w punktach bazowych. Jeden odczyt na cel. Wynik przyjmuj po porównaniu całego klucza. Dopiero wtedy odśwież zainteresowane widoki.

### V5.A · sesje po lewej

- **Edycja** D/SessionOverviewView, D/TerminalWindow.Overview, T/+SessionOverviewChecks. **Odczyt** J/sidebar.js (row, group, link), CSS/shell.css od `#sidebar`, D/SessionController.Sessions i ReadDomainsAsync.
- W BuildSessionOverview i RefreshSessionOverview zachowaj wybór po ID, obsługę zakończonej sesji oraz zmianę generacji. Oddziel wskazanie w liście od aktywacji przez OpenAsync. W Update i RenderSelection pokaż powłokę, PID, rolę lub status i rozróżnij sesje o tej samej nazwie. Wyświetl zajętość domen z RefreshOverviewDomainsAsync. Bez potwierdzonego przypisania pokaż brak danych.
- FocusList, Enter, kliknięcie, ukrycie i ponowne otwarcie muszą działać z przewijaniem. Nie przenoś samoczynnie klawiatury podczas aktualizacji listy. Przekaż L żądanie otwarcia narzędzia przez identyfikator.
- Dowód D1 i `sidebar-duplicates`. Odtwórz zniknięcie wybranego procesu, ponowne połączenie i opóźnioną odpowiedź domen. Sprawdź brak reaktywacji zakończonej sesji.

### V5.B · inspektor po prawej

- **Edycja** D/ResourceInspector, D/TerminalWindow.Resources, D/+ResourceSampleCoordinator, T/+ResourceSampleChecks. **Odczyt** J/inspector.js (limits, cpuSlider, inputOwner, sample), CSS/shell.css od `#inspector`, D/SessionController.ReadResourcesAsync, D/PreviewProbe.CheckResourcesAsync.
- Z ShowAsync wydziel zawartość dokowaną. Zachowaj semantykę ShowResourcesAsync wywoływanego z ALC, w tym odrzucenie niewłaściwego widoku. Uzgodnij z L zakończenie zadania po otwarciu widoku bez oczekiwania na jego zamknięcie. Użyj DescribeSession i FormatResources jako źródeł mapowania.
- Odczyt przez ReadResourcesAsync(id, null, null, token). Anuluj przy zmianie celu, zamknięciu i utracie hosta. Rozróżnij limit żądany, lokalny, nadrzędny oraz niedostępny pomiar. Czas CPU to licznik, nie bieżące użycie procentowe. Przy braku wiarygodnego pomiaru pokaż stan nieznany. Suwak wywołuje operację C dopiero po zatwierdzeniu.
- Dowód D1, `inspector-writer` i `inspector-observer`. Wymuś kolejność odpowiedzi B przed A po zmianie sesji A→B. Po zamknięciu nie może zostać aktywny timer ani zdarzenie aktualizujące nowy widok.

### V5.C · Resources i jedna reguła zapisu CPU

- **Edycja** D/+ResourcesView, D/+SessionCpuLimit, D/TerminalWindow.Alc w zakresie CpuLimit, T/+SessionCpuLimitChecks. **Odczyt** J/resources.js, CSS/surfaces.css, J/inspector.js, `docs/mockups/js/app/limits.js`, D/SessionController.ActiveWriter i ReadResourcesAsync, `src/AL.SessionHost/OwnedSession.cs`.
- Karta pokazuje stan hosta, dostępne dane domen oraz szczegóły aktywnej sesji. Korzysta z kontraktu L i odczytu B. Nie uruchamiaj drugiego cyklu próbkowania. Globalne i domenowe limity CPU, historia bez próbek i nieznana egzekucja pozostają jawnie niedostępne. SetDomainLimitAsync dotyczy slotów.
- Użyj wspólnego sprawdzenia dla Commands i suwaka. Zachowaj przechwycony SessionTarget(Id, Epoch, Activation), ponownie porównaj z ActiveWriter przy zatwierdzeniu i przekaż go do ReadResourcesAsync(id, writer, basisPoints, token). Zachowaj walidację ALC i hosta. 100 punktów bazowych to 1%. Potwierdź wynik odpowiedzią hosta, obsłuż odmowę, odłączenie i zmianę widoku podczas zapisu.
- Dowód D1+D2, `resources`, przypadek obserwatora i utrata prawa między rozpoczęciem edycji a zatwierdzeniem. Odczytaj pierwotny limit przed próbą i sprawdź stan po odmowie. Testy zmian wykonuj na sesji testowej.

**V5.L → V5.OK.** L wiąże wspólny stan z oboma widokami, dodaje wejścia z palety i nawigacji, aktualizuje CheckResourcesAsync i CheckTakeoverAsync. Sprawdza 759/760/761 DIP oraz 1040 i 1920, oba panele boczne, zmianę rozmiaru PTY tylko po rzeczywistej zmianie miejsca, dwie sesje oraz dwa okna tej samej sesji. Wymaga D1, D2, D4, R i potwierdzenia, że po przejęciu kontroli stary writer nie zmieni limitu żadną ścieżką. Osobna próba według VALIDATION przy zmianie sposobu egzekwowania limitów.

## V6 · Settings, Layouts i powrót do pracy

**V6.0 · L.** Rozszerz D/WorkspaceToolHost i D/+TerminalWindow.Tools. Referencje J/workspace.js, J/titlebar.js, `docs/mockups/js/app/tabs.js`. Ustal operacje otwarcia, aktywacji, zamknięcia i powrotu do ostatniego istniejącego panelu. Propozycja to jedna karta danego narzędzia na okno. Przekaż A i B miejsce montowania i callback zamknięcia, a C listę identyfikatorów. Rozdziel zamknięcie narzędzia od CloseTabAsync sesji. Ctrl+Tab, Ctrl+Shift+Tab i Ctrl+Shift+W mają działać w widocznej kolejności. Narzędzia nie trafiają do migawek terminali. Gdy fokus jest na karcie narzędzia, nie wysyłaj tekstu do ukrytego PTY.

### V6.A · Settings

- **Edycja** D/TerminalWindow.Settings, D/+SettingsView, T/DesktopPreferencesChecks. **Odczyt** J/settings.js (appearance, capture, shortcut), CSS/surfaces.css, D/DesktopPreferencesStore, D/TerminalWindow.Theme, .Profiles, .Domains i .AlcShortcuts.
- Zachowaj wejście OpenSettingsAsync, zastąp listę przycisków dialogu kartą z sekcjami wyglądu, nowych sesji i klawiatury. Podepnij ChooseTheme, ChooseDefaultShellAsync, ChooseDomainAsync, ChooseAlcShortcutsAsync. Istniejące edytory zachowaj, dopóki równoważne kontrolki nie przejdą testów. Oddziel podgląd od CommitTheme i zapisania domyślnego motywu kolejnych okien.
- Obsłuż Automatic, niedostępną powłokę, konflikt skrótów, anulowanie, błąd odczytu i zapisu. Nie zmieniaj uruchomionej powłoki po zmianie preferencji. Nie oferuj zapisu dowolnych skrótów ani dziedziczenia stylów bez obsługi w modelu.
- Dowód D1, `settings`, `settings-conflict`, ponowne otwarcie okna z izolowanymi preferencjami. Sprawdź, że zmieniony skrót działa, poprzedni nie otwiera już narzędzia i anulowanie przywraca motyw.

### V6.B · Layouts

- **Edycja** D/+LayoutsView, D/WorkspaceSnapshotDialog, D/TerminalWindow.Snapshots, T/WorkspaceLayoutChecks. **Odczyt** J/layouts.js (preview, detail, save), CSS/surfaces.css, `docs/mockups/js/app/layouts.js`, D/WorkspaceStorage, D/PaneWorkspaceWindow.Snapshots, `src/AL.Workspaces/WorkspaceSnapshotStore.cs` i `WorkspaceRestorePlanner.cs`.
- Wydziel listę, szczegóły i miniaturę drzewa z ChooseAsync. Zachowaj wywołania dialogu z osobnego okna paneli. List i Load poza wątkiem UI, sprawdzenie bieżącego ID po await. Uwzględnij pustą listę, uszkodzony wpis, błąd odczytu, błędną nazwę i ponowny zapis.
- Powiąż SaveMainLayoutAsync i SaveMainSnapshotAsync z akcjami widoku. W OpenMainLayoutAsync wydziel obsługę wybranego snapshotu i opcjonalnego PaneId. Przywracaj pełny układ lub wyłącznie żądany panel przez WorkspaceRestorePlanner.Plan i OpenRestoredMainWindowAsync. Zachowaj rozróżnienie żywego właściciela, zakończonej sesji i nowego hosta. Bez automatycznego wykonania tekstu zapisanego w terminalu. Delete wymaga osobnego kontraktu repozytorium i testów trwałości.
- Dowód D1+D3, `layouts-tree`, `layouts-unavailable`. Otwórz zapis 2×2, pojedynczy panel i migawkę po wymianie hosta. Sprawdź, czy podgląd nie tworzy procesów, a błąd nie zamyka bieżącego workspace.

### V6.C · niezależne próby przejść

- **Edycja** D/+ToolNavigationProbe, D/WorkspaceSnapshotProbe, T/+ToolNavigationChecks. **Odczyt** D/PreviewProbe.CheckWorkspaceAsync i CheckThemesAsync, D/WorkspaceSnapshotProbe.CheckMainWindowAsync, CheckLiveOwnerAsync i CheckReplacementOwnerAsync. L rejestruje nowe wywołania w PreviewProbe. C zaczyna od scenariuszy na kontrakcie V6.0 i powtarza je po integracji A+B.
- Zapisz stan początkowy dwóch sesji, PID, identyfikator aktywnego panelu, zaznaczenie, właściciela wejścia i geometrię. Przejdź Terminal → Settings → Layouts → Resources → Terminal, także myszą i w drugim oknie. Sprawdź ponowne otwarcie tej samej karty, zamknięcie ostatniej sesji w tle, brak sesji przy starcie i próbę pisania w polu ustawień.
- Dowód D1+D3, ślad aktywnego widoku przed i po każdym kroku, PID-y i potwierdzenie wejścia wyłącznie z docelowej sesji. Przy awarii wskaż pierwszy błędny krok, właściciela i minimalny scenariusz.

**V6.L → V6.OK.** L aktualizuje SelectViewAsync, CycleViewAsync, CloseViewAsync, RefreshWorkspace, pasek celu i obsługę narzędzi w palecie. Potwierdza w D1, D3, D4 i R trwałość po ponownym uruchomieniu, odtworzenie i brak dodatkowej sesji po zamknięciu narzędzi. Wykonuje niezależny przegląd zmian odczytu lub zapisu, zachowuje zgodność dotychczasowych migawek.

## V7 · odbiór konkretnej paczki

**V7.0 · L.** Zamroź wejścia, identyfikator paczki i wersję makiety. Wykonaj D1–D4 oraz R, zachowaj manifesty app i lab oraz wynik każdego procesu. Rozdaj ścieżki do tej samej wersji i osobne katalogi wyników. A może analizować zapisane obrazy podczas prób B. B i C rezerwują pulpit po kolei, jeśli używają tej samej interaktywnej sesji Windows. Testy z fokusem, zmieniające rozmiar i pomiary wydajności nie mogą sobie przeszkadzać.

| Właściciel | Wejście i przebieg | Wyjście w docs/evidence/AVALONIA-G2V/V7/ |
|---|---|---|
| V7.A · wygląd | Obrazy V3, referencje JS i obrazy z PreviewProbe.Capture oraz PaneWorkspaceProbe. Porównaj stan po stanie w tym samym rozmiarze i motywie. Zmierz wysokości, krawędzie, tekst, obcięcia, fokus, ikony, kontrast, pasek celu i widoczność akcji. | `visual.md`, katalog `visual/` z parami JS i Avalonia oraz opisanymi różnicami. |
| V7.B · obsługa | D/TerminalWindow.Commands.WorkspaceKeyDown, D/TerminalWindow.Panes, D/TerminalWindow.Chrome, `tests/Integration/DesktopDpi/`. Przejdź cały scenariusz ręcznie klawiaturą i myszą, przetestuj F11, zmianę rozmiaru, przeciąganie, przejście między monitorami i przejęcie kontroli w drugim oknie. | `interaction.md`, katalog `interaction/` z parametrami monitorów i stanem fokusu. Oddziel symulację od fizycznego DPI. |
| V7.C · sesje i dane | Raporty preview, workspace-probe, snapshot-probe i WindowRecovery. Porównaj identyfikatory sesji i epoki, potwierdź izolację wejścia, odmowę po utracie praw, powrót po luce i zachowanie ustawień. Przetestuj odtworzenie na izolowanej bazie. | `sessions.md`, katalog `sessions/` z wynikami i pierwszym nieudanym krokiem. Oznacz brakujące dowody. |
| V7.L · decyzja | Sprawdź manifest, wyniki wszystkich ośmiu scenariuszy, zrzuty, kontrprzykłady z A–C oraz uruchomienie skryptami. Przejrzyj zmiany w uprawnieniach i trwałości osobiście. | `results.md`, `summary.json`, odnośniki do dowodów, lista odchyleń i kolejka poprawek. Bez wysyłania paczki na zewnątrz. |

### Macierz porównania

| Przypadek | Wymagany dowód |
|---|---|
| Carbon 1920 × 1050, 100% | Start, jedna sesja, paleta, Commands, Find, sidebar, inspector, Resources, Settings, Layouts. Para obrazów JS i Avalonia dla każdego stanu. Współrzędne liczone od obszaru klienta. |
| Carbon 1040 × 680 | Dwie powłoki tego samego typu, Find po prawej, otwarte oba boki, rozwinięte Commands, przejęcie i odmowa zapisu. Zanotuj docelowy PID i aktywny panel. |
| 740 × 440 DIP, 100/150/200% | Trzy zakładki, ikona palety, nakładki, przewijanie, zamknięcie klawiaturą, brak uciętych przycisków. Wymiary fizyczne raportuj oddzielnie. |
| Progi 759/760/761 i 1099/1100/1101 DIP | Przejście dokowanie ↔ nakładka i pełne pole ↔ ikona. Nie zgub wyboru ani fokusu. |
| Wszystkie osiem motywów | Po jednym przejściu przez terminal, paletę, zaznaczenie, wyłączony suwak, Settings i powrót. Sprawdź widoczność tekstu, stanów i jawnych kolorów VT. |
| Dwa okna na różnych skalach | Fizyczna zmiana monitora, F11, powrót, przejęcie, odmowa z drugiego okna i odłączenie bez zamknięcia procesu. |

Nie porównuj treści promptu piksel po pikselu. Kontroluj geometrię na tle tego samego stanu, kolory jednolitych obszarów i dostępność działań. Punkty odniesienia V3 to 28 DIP ramy, 24 DIP nagłówka panelu i 25 DIP stopki z separatorem. Zapisz pozycję każdej niezamierzonej różnicy i decyzję o poprawce lub uzasadnienie odstępstwa.

### Polecenia i dowody dla wszystkich fal

Uruchamiaj z katalogu głównego w PowerShell. D1 dotyczy Desktop, D2 parsera i rejestru, D3 trwałości, D4 DPI i narzędzi. L wykonuje pełną serię przed odbiorem. Przy zmianach IPC lub hosta dołącz zestawy z [VALIDATION](../VALIDATION.md) z właściwą biblioteką Core. Przy braku wymaganej platformy zapisz blokadę.

```powershell
$groups = @{
    D1 = @('Unit/AL.Desktop.Tests')
    D2 = @('Unit/AL.Commands.Parser.Tests', 'Unit/AL.Commands.Registry.Tests')
    D3 = @('Unit/AL.Workspaces.Tests')
    D4 = @('Integration/DesktopDpi')
}
foreach ($group in 'D1','D2','D3','D4') {
    foreach ($project in $groups[$group]) {
        rtk proxy dotnet run --project "tests/$project" -c Release -p:RestoreLockedMode=true
        if ($LASTEXITCODE) { throw "Failed $project" }
    }
}
rtk proxy node --test docs/mockups/tests/regression.cjs
if ($LASTEXITCODE) { throw 'Mockup regression failed' }
rtk proxy python -B -m unittest discover -s tools/r02
if ($LASTEXITCODE) { throw 'Tool tests failed' }
```

**R · L po każdej integracji V4, V5, V6 i V7.** Ustaw aktualny etap. Nowy katalog chroni poprzednią próbę. Zachowaj też katalog stage wypisany przez WindowRecovery.

```powershell
$wave = 'V4'
$id = [guid]::NewGuid().ToString('N')
$stage = Join-Path $PWD "artifacts/AVALONIA-$wave-$id"
$report = Join-Path $PWD "artifacts/AVALONIA-$wave-tests-$id"
rtk proxy python -B tools/r02/publish.py $stage --tests
if ($LASTEXITCODE) { throw 'Native AOT build failed' }
rtk proxy python -B tools/r02/regression.py $stage $report
if ($LASTEXITCODE) { throw "Regression failed $report" }
rtk proxy python -B tests/Integration/WindowRecovery/run.py (Join-Path $stage 'lab')
if ($LASTEXITCODE) { throw 'WindowRecovery failed' }
rtk proxy python -B tools/r02/current_release.py --check $stage
if ($LASTEXITCODE) { throw 'Package inputs changed' }
```

Sprawdź osobno statusy self-test, probe, preview, vim-probe, workspace-probe, snapshot-probe, cli-probe, extension-probe. Wynik SKIP nie oznacza PASS. Dopiero po odbiorze L oznacza nowy katalog paczki plikiem `run.ready` według konwencji launchera. Porównuje ścieżki z `rtk proxy powershell.exe -NoProfile -File .\run.ps1 -BuildOnly` i `rtk proxy "$env:ProgramFiles\Git\bin\bash.exe" ./run.sh -BuildOnly` z oczekiwanym `$stage/app/AL.Desktop.exe`. BuildOnly potwierdza wybór paczki. Działanie okna wymaga osobnego uruchomienia.

### Rejestr i wznowienie

Po każdej bramce L zapisuje w `docs/evidence/AVALONIA-G2V/<etap>/results.md` identyfikator paczki, platformę, rozmiar, skalę, motyw, komendy, oczekiwany i uzyskany wynik, ścieżki do obrazów, ręczne próby, ograniczenia i następny węzeł. Przed włączeniem dowodów usuń z nich prywatne dane i zbędne logi. Dodaj wybrane pliki do `IT-0011B.scope.json`, zaktualizuj `IT-0011B.brief.md` i wykonaj lokalne snapshot → preview → publish → handoff według [SoftwareGraph](../SOFTWAREGRAPH.md). Wymagaj aktualnego poprzednika i sprawdź CURRENT.

| Etap | Odbiór Windows | Zakres |
|---|---|---|
| [V4](../evidence/AVALONIA-G2V/V4/results.md) | 8/8 + WindowRecovery | Paleta, Commands, Find i izolacja wejścia |
| [V5](../evidence/AVALONIA-G2V/V5/results.md) | 8/8 + WindowRecovery | Pasek boczny, inspektor, Resources i prawo do zapisu |
| [V6](../evidence/AVALONIA-G2V/V6/results.md) | 8/8 + WindowRecovery | Settings, Layouts i odtworzenie w drugim oknie |
| [V7](../evidence/AVALONIA-G2V/V7/results.md) | 8/8 + WindowRecovery | Porównanie 12 widoków, testy motywów i przejęcia. Otwarte próby sprzętowe |

Błąd działania, utrata sesji lub danych, nieuprawniona akcja, brak dostępu do podstawowej funkcji i niezaliczona regresja blokują dany odbiór. Brak sprzętu daje odbiór częściowy. Rozszerzenia, Agents, Ask AL, MCP, Rules, Labs, Connections, Activity i nowe mechanizmy hosta pozostają w osobnych etapach [roadmapy](../ROADMAP.md). Zachowaj dostęp do już działających funkcji natywnych, w tym dostawcy sesji z rozszerzenia.
