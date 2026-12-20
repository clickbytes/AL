# AL jako codzienny terminal Windows

**Następna iteracja** · [Pięć kart wykonawczych dla Luny High, zależności, granice zmian i odbiór](TERMINAL-DAILY-LUNA.md)

Stan roboczy z 20.12.2026. Audyt kodu, istniejących pomiarów i [makiety](../mockups/README.md). Oznaczenia D0–D9 są lokalne dla tego planu. Nie zmieniają numeracji [roadmapy](../ROADMAP.md). Poniższe wymagania i progi opisują plan. [Raport pierwszej iteracji](../evidence/AVALONIA-SESSIONS/DailyTerminal/results.md) oddziela wdrożone zmiany od otwartych prób.

## 1. Kiedy można w nim przepracować dzień

Użytkownik otwiera wczorajszy projekt, uruchamia build, w drugim panelu edytuje plik, wraca do pierwszego błędu, kopiuje go i zamyka okno. Nazajutrz widzi układ i katalogi. Jeżeli proces przeżył, wraca do niego. Jeżeli host zniknął, rozumie, co można odtworzyć. Do żadnego z tych kroków nie potrzebuje znać PID ani komend administracyjnych AL.

Trzy osobne decyzje o gotowości

1. **Terminal lokalny** wymaga poprawnego wejścia, obrazu, historii, kopiowania, działania aplikacji pełnoekranowych i przewidywalnej wydajności.
2. **AL do codziennej pracy** dodaje niezawodne sesje, sterowanie klawiaturą, spójne motywy, diagnostykę i czytelne granice uprawnień.
3. **Wydanie publiczne** dodatkowo wymaga zakresu wsparcia, testów paczki, aktualizacji, wycofania i dowodów IT-0022–24. Linux, SSH i funkcje AI dostają oddzielne deklaracje wsparcia.

## 2. Stan bazowy i ryzyko

Ścieżki bez prefiksu w częściach o UI są względem `src/Apps/AL.Desktop/`. Oznaczenie „sprawdzić” oznacza brak wystarczającego dowodu w tej analizie.

| Obszar | Co już jest | Co ogranicza użytkownika lub wymaga dowodu |
|---|---|---|
| Konsola | Windows ConPTY, osobny SessionHost, silnik Devolutions, ramki i zmiany | Zgodność całej drogi klawisz → proces → komórka przy zmianach trybu i rozmiaru |
| Historia | Host przechowuje do 10 000 wierszy. Ramka zawiera do 100 ostatnich wierszy, a starsze strony są wczytywane przy przewijaniu lub przez Earlier w Find. Okno zmian to 65 536 bajtów i najwyżej 1024 zmiany | Długi build może wyprzeć najstarsze wiersze. Okno zmian służy synchronizacji |
| Szukanie | `Terminal/Search/TerminalSearch.cs` przegląda historię i widoczne wiersze ramki | Brak dowodu wyszukiwania po pełnej długiej historii i przez miękkie zawinięcia |
| Wejście | `Terminal/TerminalInput.cs` obsługuje m.in. tryb kursora aplikacji i F1. Wklejanie usuwa kontrolki, zamienia tab na cztery spacje i ogranicza tekst do 8192 jednostek UTF-16 | Sprawdzić AltGr, IME, kombinacje modyfikatorów, wklejanie Makefile, duże bloki i aplikacje przejmujące mysz |
| Paleta | Sześć kategorii, pasek koloru, glif, etykieta, cel, aliasy, powody blokady i część ID. Rename session/screen/pane, focus, split, move, swap, preview i end już mają wpisy | Część pozycji znika zależnie od kontekstu. Brakuje spójnego dostępu do operacji na tekście i historii |
| Sesje | Odtwarzanie układu, zapisy SQLite, ponowne podłączenie, Session Manager, archiwum tekstu i odzyskiwanie katalogu | Zweryfikować pełny cykl po zmianie wersji, utracie hosta i restarcie OS. Archiwum jest kopią tekstu |
| Zasoby | Budżety sesji i ekranów planują limity terminali. Według [README](../../README.md) obecna granica pojedynczego terminala to 5% CPU hosta | Wspólny terminal liczyć raz. Po zmianie układu trzeba ponowić zastosowanie. Częściowy sukces musi być widoczny |
| Wygląd | Osiem motywów, własna rama, AL Home, dialogi, nagłówki i stopki paneli | Sprawdzić stany aktywne i nieaktywne, jasne motywy, podgląd, elementy platformowe, kolory ANSI i zawężenie okna |

## 3. Graf wykonania

```mermaid
flowchart TD
    D0["D0 · scenariusze i pomiar wejściowy"]
    D0 --> D1["D1 · katalog akcji i cel"]
    D0 --> D2["D2 · motywy i hierarchia"]
    D0 --> D3["D3 · opóźnienie i zgodność"]
    D1 --> D4["D4 · paleta i klawiatura"]
    D2 --> D4
    D3 --> D5["D5 · historia i wyszukiwanie"]
    D3 --> D6["D6 · wejście, TUI i schowek"]
    D1 --> D7["D7 · przywracanie i własność"]
    D2 --> D8["D8 · Home, zasoby i ustawienia"]
    D7 --> D8
    D4 --> D9{"D9 · próba dnia pracy"}
    D5 --> D9
    D6 --> D9
    D8 --> D9
```

D4 udostępnia najpierw istniejące operacje. D5–D8 rejestrują kolejne dopiero wraz z obsługą. Połączenie z hostem i aktualny tryb wejścia są sprawdzane przy wykonaniu. Zmiany protokołu wymagają osobnej próby ze starszym hostem przed połączeniem gałęzi.

## 4. D0 i D3 — zmierzyć miejsce oczekiwania

W [poprzedniej próbie](../evidence/AVALONIA-SESSIONS/Listing/results.md) dla 8000 plików mediana do narysowania zmieniła się z 1509,8 na 1551,7 ms, a czas CPU Desktop z 867,2 na 257,8 ms. Mediana czasu powłoki po zmianie wynosiła 1516 ms. Pomiar nie rozstrzyga przyczyny obserwowanych przez użytkownika 3 s. Nie odejmować median jako pomiaru czasu renderowania.

1. Zapisać wersje Desktop, hosta, systemu i powłoki, profil, liczbę CPU, limity, rozmiar siatki, DPI i identyfikator artefaktu. Zaczynać od Release AOT, 198×46, 800 i 8000 plików, PowerShell 7 z NoProfile. Następnie rzeczywisty profil i CMD.
2. Porównać enumerację bez wyjścia, gotowy bufor, `ls -Name`, zwykłe `ls`, log kolorowy i log nadpisujący postęp przez CR. Użyć istniejącego `--perf listing`. Dla każdego wariantu osobno mierzyć pierwszą widoczną zmianę i końcowy znacznik.
3. Rejestrować czasy wejścia, odczytu PTY, aktualizacji silnika, wysłania ramki, odbioru i rysowania na wspólnej osi czasu. Zapisywać ilość danych, resynchronizacje, długości kolejek, CPU i pamięć. Zbierać liczniki bez zawartości terminala.
4. Drugi panel wysyła numerowane znaki do procesu echo podczas zalewu pierwszego. Porównać 1, 2 i 4 panele oraz odłączonego czytelnika. Zbadać narzut automatycznych migawek i próbkowania stopki osobnymi porównaniami.
5. Proponowany próg p95 od wejścia do narysowania echa poniżej 50 ms bez obciążenia i 100 ms podczas zalewu. Minimum 200 znaków na wariant, zero braków i duplikatów. Dla całych poleceń zebrać po 30 par A/B ze zmienną kolejnością i osobno zimny start. Raportować medianę, p95 i najgorszą próbę.
6. Jeżeli dominuje powłoka, porównać polityki CPU w odizolowanej próbie. Jeżeli dominuje transport, sprawdzić częstotliwość pełnych ramek. Jeżeli dominuje UI, mierzyć liczbę unieważnień i koszt `Terminal/TerminalView.cs`. Zachować wszystkie bajty PTY, scalać tylko zbędne odświeżenia. Decyzję o zmianie limitów podjąć osobno.

## 5. D1 i D4 — paleta jako wspólny dostęp do działań

### Kontrakt i miejsca zmian

| Plik | Praca |
|---|---|
| `Commands/PaletteState.cs` | Rozdzielić stałe ID operacji i klucz celu. Obecnie `DistinctBy` korzysta z ID lub kategorii, tytułu i celu. Dwa identycznie nazwane panele muszą pozostać rozróżnialne |
| `Commands/TerminalWindow.Commands.cs` | Składać dostawców działań i stan UI. Przejrzeć wczesne wyjścia przy Busy i rozłączeniu. Lokalne działania, np. kopiowanie widocznego tekstu, zachować tam, gdzie są bezpieczne |
| `Commands/TerminalWindow.PaletteTargets.cs`, `SelectionPalette.cs` | Zapamiętać właściwy identyfikator okna, sesji, ekranu, panelu i generację hosta. Po zmianie celu odmówić i odświeżyć listę. Po dialogu ponowić kontrolę |
| `Commands/PanePalette.cs`, `SessionPalette.cs`, `WorkspacePalette.cs`, `HostPalette.cs` | Każdy dostawca opisuje działania swojej domeny. Przenieść wspólne wykonanie do obsługi używanej także przez menu i skróty |
| `Commands/CommandPalette.cs` | Renderować kategorię, glif, cel, skrót i przyczynę blokady. Zachować sterowanie strzałkami, Enter i Esc, przewijanie do zaznaczenia i fokus po zamknięciu |
| `src/Features/AL.Commands/Capabilities/CapabilityRegistry.cs` | Używać istniejących uprawnień operacji hosta. Lokalne przełączanie widoku pozostaje w Desktop. Zdarzenia PTY nadal na osobnym kanale |

Proponowana tożsamość wpisu to operacja + cel + wariant, np. `pane.focus` + GUID panelu, `font.set` + GUID widoku + rozmiar. Obecne ID zawierające GUID zachować w adapterze do czasu migracji konsumentów. W historii zapamiętać wyłącznie ID udanych, bezpiecznych operacji. Bez tekstu zapytania, schowka, nazw projektów i automatycznego powtarzania skutków.

### Kolejka poleceń

| Kolejność | Grupa | Zakres i kryterium |
|---|---|---|
| 1 | Terminal · tekst | Find, Find next/previous, Copy selection, Paste, Select all loaded text, Scroll to bottom. Wykorzystać obecne mechanizmy wyszukiwania i wklejania. Nie wysyłać Ctrl+C do programu podczas kopiowania |
| 2 | Pane | Uporządkować istniejące Rename, Split right/down, Move to new screen/window, Swap next i Detach. Dodać Focus left/right/up/down, Zoom/Restore pane, Equalize splits. Zoom zachowuje proporcje do przywrócenia |
| 3 | Screen | New, Switch, Rename, Detach, Recover, Move left/right, Move to window. Wskazywać sesję i nazwę ekranu. Przy ostatnim panelu wyjaśnić przejście do Detach screen |
| 4 | Session | New, Browse, Resume, Rename, Save layout, Close session, Delete saved session. Zamknięcie odłącza widoki danej sesji po pokazaniu zakresu. Usunięcie zapisu wymaga wskazania konkretnego rekordu |
| 5 | Window / App | New, Switch, Rename window, Close window, Full screen, Home, Back to terminal, Theme, Settings, Keyboard shortcuts. Domyślna nazwa okna wynika z sesji, ręczna etykieta dotyczy tylko okna |
| 6 | Terminal · proces | Preview, Take control, End terminal, Open working folder, Copy path. Dla folderu wymagać potwierdzonej lokalnej ścieżki i obsłużyć brak katalogu. Zakończenie pokazuje wszystkie zależne widoki |
| 7 | Historia | Clear view, Clear scrollback i Delete archive mają różne skutki. Określić zakres lokalny lub współdzielony. Nie emulować czyszczenia przez wpisywanie polecenia do shella |
| 8 | Resources / Settings | Inspect resources, Edit session budget, Apply policy, Reset terminal cap, Toggle footer item. Wyświetlić zakres i skutki. Zmiana limitu wymaga aktualnego prawa do zapisu |

### Zachowanie podczas wyszukiwania

- Pusta fraza pokazuje kilka najczęstszych bezpiecznych czynności dla bieżącego widoku, potem ostatnie używane i resztę. Po wpisaniu frazy pierwszeństwo ma dokładny tytuł, potem początek słowa, alias i cel. Remisy rozstrzyga aktywny kontekst i stabilna kolejność.
- Zapytania próbne to `rename`, `split`, `find`, `close`, `kill`, `restore`, `pane api` i `session main`. Dodać aliasy panel/pane, tab/screen, folder/cwd. Przy `close` priorytet ma odłączenie. Nigdy nie zastępować go automatycznie zakończeniem procesu.
- Wpis zablokowany pozostaje widoczny przy pasującym zapytaniu i podaje powód, np. „Read-only view”, „No selection”, „Host disconnected”. Enter nie wykonuje sąsiedniego wyniku. Nie ujawniać niedostępnych celów innych użytkowników.
- Po Esc przywrócić poprzedni fokus. Po wykonaniu Focus pane pozostawić go w wybranym panelu. Jeśli cel zniknął, wrócić do aktywnego widoku. Skróty odczytywać z jednego przypisania, sprawdzać konflikty z aplikacją i nie przejmować zwykłego Ctrl+C.
- Próba D4 w `tests/Unit/Apps/AL.Desktop.Tests/PaletteChecks.cs` obejmuje kolizje nazw, powtórny Enter, odłączenie hosta między otwarciem a Enter, przejście writer → observer podczas potwierdzenia, zmianę języka etykiety oraz brak aktywnego terminala. W DesktopDpi sprawdzić sterowanie samą klawiaturą.
## 6. D2 — jeden język wizualny

### Hierarchia i układ

```text
 AL   [Main Session · 2] [Docs · 1] +                Search   ◫  −  □  ×
      [Build] [Editor]                                      + New screen
 ┌──────────────────────────────────────┬────────────────────────────────┐
 │ PowerShell 7 · API                   │ Logs · Read only               │
 │ PS E:\Git\AL>                        │ build completed                │
 │                                      │                                │
 │ AL  ·  main                CPU 2%    │ Logs                   CPU —   │
 └──────────────────────────────────────┴────────────────────────────────┘
 Terminal   Commands      12 lines copied                     In control
```

- Rząd 1 oznacza sesje. Rząd 2 oznacza ekrany bieżącej sesji i domyślnie znika przy jednym ekranie. Nazwa powłoki zostaje w panelu. Okno jest kontenerem widoku. Panel wskazuje terminal, więc obserwator tego samego procesu nie zwiększa liczby procesów.
- Rozdzielić trzy sygnały. Aktywna karta ma tło i podkreślenie, panel z fokusem ma obrys, a zużycie ma osobny miernik z liczbą w podpowiedzi. Przy braku próbki pokazać „—”. Wysokie CPU nie oznacza awarii. Rozróżnić procent całej maszyny i wykorzystanie przydziału.
- Zachować prostokątne karty i obecną gęstość `Workspaces/WorkspaceStyle.cs` jako wariant Compact, czyli tytuł 28, pasek 24, wiersz 22, tekst 12 i glif 14 DIP. Porównać z Comfortable 34/30/28/13/16 DIP. Rozmiar czcionki terminala pozostaje niezależny.
- Przy 8 ekranach zapewnić przewijanie aktywnej karty do widoku, menu wszystkich ekranów i pełną nazwę w podpowiedzi. Skracać środek ścieżki. Przy ograniczonej szerokości ukryć najpierw drugorzędne metryki, zachować nazwę, stan dostępu i dostęp do akcji.
- W Explorerze pokazać sesję → ekran → panel. Oddzielny spis All terminals zawiera również odłączone procesy. Pojedynczy klik wybiera, oko otwiera podgląd bez przejęcia, osobna akcja otwiera terminal. Kosz z etykietą End terminal i potwierdzeniem skutków. PID wyłącznie w szczegółach.
- `Shell/TerminalWindow.AlHome.cs` używa przestrzeni roboczej. Zachować górne rzędy i dolny pasek, schować boczne doki na czas Home. W jednym rzędzie umieścić **← Back to terminal** oraz Home, Sessions, Resources, Layouts, Settings. Powrót odtwarza doki, aktywny panel, przewinięcie i fokus. Esc zamyka najpierw najwyższą warstwę.

### Paleta po zmianie

```text
 Find a command or session                         Esc
 ┃  ⌕   Find in terminal                 Terminal   …
 ┃      Main / Build / API
 ┃  ◫   Split right                      Pane
 ┃      Main / Build / API
 ┃  ×   End terminal…                    Terminal
 ┃      Read-only view
```

W `Commands/CommandPalette.cs` pozostawić pasek kategorii 3 DIP. Glif wektorowy ma kolor tekstu. Nazwa domeny pozostaje czytelna bez koloru. Tytuły, etykiety i skróty mają wspólne osie. Drugi wiersz tylko dla rzeczywistego celu lub powodu blokady. Długie opisy dostępne również dla czytnika. Działania kończące proces wyróżnić słowem i potwierdzeniem. Czerwieni nie używać równocześnie jako neutralnego koloru domeny i alarmu.

### Motywy i mierzalne problemy

W `Terminal/TerminalTheme.cs` są nazwa i siedem kolorów. Poniższe wyniki policzono z wartości RGB w kodzie. Kanał sRGB w zakresie 0–1 linearyzowano przez c/12,92 do 0,04045, powyżej przez ((c+0,055)/1,055)^2,4. Luminancja to suma kanałów z wagami 0,2126 / 0,7152 / 0,0722. Wynik to stosunek jaśniejszej do ciemniejszej luminancji po dodaniu 0,05 do obu. To analiza par, bez pomiaru renderowanych kontrolek i przezroczystości.

| Motyw | Text / Background | Muted / Selected | Text / Selected | Border / Surface |
|---|---:|---:|---:|---:|
| Carbon | 12,20 | 3,65 | 6,06 | 1,55 |
| Midnight | 14,24 | 4,47 | 7,62 | 2,07 |
| Arctic | 12,90 | 4,33 | 9,92 | 2,28 |
| Forest | 13,72 | 3,97 | 6,23 | 2,26 |
| Ember | 13,28 | 4,35 | 7,41 | 2,18 |
| Paper | 13,24 | 4,52 | 9,52 | 2,17 |
| Contrast | 21,00 | 7,99 | 11,73 | 9,51 |
| OLED | 17,16 | 5,93 | 10,42 | 2,05 |

1. Dla małych napisów przyjąć projektowo minimum 4,5 do 1. Na zaznaczeniu użyć Text dla istotnych informacji lub dobrać osobny SelectedMuted. Nie rozjaśniać całego motywu. Na pięciu paletach para Muted / Selected wymaga uwagi.
2. Dla istotnego wskaźnika fokusu założyć 3 do 1 względem sąsiadującego tła. Border pozostawić do dekoracyjnych podziałów. Jako jedyny sygnał fokusu na Surface byłby zbyt słaby w siedmiu motywach.
3. Dodać role Field, Hover, Focus, OnSelected, Success, Warning, Danger i kolory kategorii w jednym resolverze. Zasilać nim `Terminal/TerminalWindow.Theme.cs`, `Shell/Dialogs/AlDialogHost.cs`, paletę, nagłówki, stopki i widoki narzędzi. Pole edycji lekko jaśniejsze w ciemnych motywach, przy jasnych zachować widoczną granicę. Zweryfikować zaznaczenie tekstu i kursor.
4. Oddzielić wygląd aplikacji od 16 kolorów ANSI terminala. Pokazać próbkę 16/256/truecolor, reverse video, zaznaczenia i kursora. Nie podmieniać jawnych kolorów RGB programów przy zmianie motywu UI. Podgląd → Esc przywraca poprzedni stan. Osobno sprawdzić zastosowanie do okna i zapis dla nowych okien.
5. Zrzuty porównawcze w ośmiu motywach przy 100% i 200% dla palety, dialogu Rename, podzielonego terminala oraz Home. Dodatkowo 125/150/175% na Carbon i Arctic. Sprawdzić pusty ekran, długie nazwy, fokus klawiatury, dezaktywację okna i ekran odłączony. Dialog ma zachować istniejącą czarną warstwę 15% i blokadę tła.

## 7. D5 — przewijanie i wyszukiwanie długich logów

1. Zmierzyć rozmiary `TerminalFrame` dla 100 wierszy. Warianty 1000 i 10 000 ocenić na kopii roboczej. Osobno mierzyć RAM hosta, koszt transferu i GC Desktop przy 1 i 8 terminalach. Zmiana samej stałej przenosi koszt historii do kolejnych ramek.
2. W `TerminalScreen` rozdzielić bieżący ekran, historię w pamięci, zmiany od offsetu i trwałe archiwum. Zaproponować identyfikator epoki bufora i rosnący numer wiersza, ograniczenia w bajtach i liniach oraz informację o zawinięciu.
3. W `src/Sessions/AL.Session.Contracts/Frames/TerminalFrame.cs` zaplanować negocjację możliwości i pobieranie stron starszej historii na żądanie. Zachować dotychczasową ścieżkę przy starym hoście. Ograniczyć żądania, odrzucić nieaktualne odpowiedzi i sprawdzić uprawnienia przy każdym odczycie.
4. Desktop utrzymuje widoczny zakres i mały bufor sąsiednich stron. Przy przewinięciu w górę zachowuje kotwicę i pokazuje liczbę nowych wierszy. Scroll to bottom wznawia śledzenie. Przy wyparciu kotwicy informuje, ile historii zniknęło.
5. Wyszukiwanie od najnowszych wyników, anulowanie poprzedniego zapytania, dalej/wstecz, licznik i zakres. Uwzględnić miękkie zawinięcia, szerokie komórki i zmianę rozmiaru. Kopiowanie zaznaczenia między stronami ma zachować logiczne linie. Jeżeli fragment wypadł, poinformować o tym przed skopiowaniem.
6. Próba z numerowanymi liniami, unikatowym błędem blisko początku i ciągłym dopisywaniem. Dla limitu 10 000 znaleźć wiersz 25 po 9000 liniach, następnie wymusić wyparcie. Powtórzyć po resize i reconnect. Wyjście z alternate screen odtwarza poprzedni bufor. Żadnego automatycznego zapisu treści na dysk.

## 8. D6 — zachowanie prawdziwych aplikacji

| Próba | Oczekiwany wynik |
|---|---|
| PowerShell 7, Windows PowerShell, CMD | Edycja długiego polecenia, historia, Home/End, Ctrl+strzałki, przerwanie Ctrl+C i ponowne wejście bez utraty fokusu |
| Polski programisty, AltGr, IME, CJK, emoji, znaki łączone | Wpis, pozycja kursora, zaznaczenie i kopia mają zgodny tekst. Osobno sprawdzić fallback fontów, zmianę DPI i połówki szerokiej komórki |
| Aplikacja testowa raportująca wejście | Potwierdzić sekwencje F1–F12, Shift+Tab, Alt, Ctrl, tryb kursora, modyfikatory i zmianę trybu po wyjściu |
| Edytor pełnoekranowy i pager, np. Neovim oraz less, jeśli dostępne | Alternate screen, zmiana rozmiaru podczas pracy, kolory, ukryty kursor, powrót do promptu, brak resztek TUI |
| Mysz i linki | Ustalić obsługiwane tryby raportowania, kółko, przeciąganie i obejście do lokalnego zaznaczenia. Linki OSC 8 otwierać świadomie z widocznym celem i ograniczeniem schematów |
| Schowek | Sprawdzić jedno- i wielowierszowe wejście, CRLF, taby, ESC, 8191/8192/8193 jednostki i emoji na granicy. Ostrzec przed wykonaniem wielu linii. Nie obcinać po cichu |
| Dwa widoki tego samego procesu | Wyłącznie aktualny writer wysyła wejście i zmienia rozmiar PTY. Obserwator przewija, wyszukuje i kopiuje lokalnie. Odebranie kontroli w trakcie dialogu blokuje wysyłkę |

Pierwsze miejsca zmian to `Terminal/TerminalInput.cs`, `Shell/TerminalWindow.cs`, `Workspaces/Panes/WorkspacePaneView.cs` i `PaneInputController.cs`. Ujednolicić przygotowanie wklejania w obu ścieżkach. Dla bracketed paste zachować obsługę znaczników i odrzucanie niebezpiecznych kontrolek. Zmianę polityki tabów sprawdzić na Makefile. Dla każdej próby zapisać osobno wynik silnika, transportu i widoku. Brak programu w środowisku oznacza NOT RUN.

## 9. D7 — co wraca po ponownym uruchomieniu

Punkty wejścia w `Workspaces/Snapshots/` to `WindowSnapshotWriter`, `WorkspaceSaveQueue`, `WindowRestorePlanner`, `WorkspaceRestoreCoordinator` oraz `src/Features/AL.Workspaces/Persistence/Sqlite/WorkspaceSnapshotStore.cs`. Rozszerzyć [plan ciągłości](SESSION-CONTINUITY.md) i próby `tests/Integration/WindowRecovery/`.

| Zdarzenie | Wymagany efekt |
|---|---|
| Zamknięcie Desktop, host nadal działa | Ta sama sesja, ekrany, proporcje, aktywny panel i te same procesy. Automatyczne wejście tylko przy wolnym prawie zapisu |
| Drugi klient jest writerem | Pokazać stan obserwatora i możliwość świadomego przejęcia. Bez automatycznego odebrania kontroli |
| Nowa wersja, poprzedni host żyje | Zweryfikować zgodność i wskazać dostępny pasujący klient. Nie uruchamiać kopii procesu ani usuwać danych działającego hosta |
| Restart systemu lub utrata hosta | Odtworzyć układ, profile i dostępne katalogi według polityki. Oznaczyć nowe procesy. Nie odtwarzać poleceń z historii |
| Katalog zniknął lub brakuje profilu | Naprawa konkretnego panelu z wyborem zastępstwa. Inne panele pozostają używalne |
| Pełny dysk, awaria w trakcie zapisu, równoczesne zamknięcie okien | Ostatnia poprawna migawka pozostaje dostępna. Pusty stan startowy nie nadpisuje działającego układu. Widoczny błąd zapisu |
| Codex lub Claude | Osobny test per dostawca i wersja z kontem testowym, właściwym projektem, anulowaniem, offline i podwójnym wznowieniem. Do odbioru ręczny wybór |

Próba referencyjna obejmuje dwie sesje, dwa okna, trzy ekrany, podział 70/30 i obserwatora. Porównać identyfikatory hosta i terminali, katalogi, aktywny ekran i liczbę procesów. PID samodzielnie nie potwierdza tożsamości. Powtórzyć po rzeczywistym restarcie na maszynie testowej.

## 10. D8 — narzędzia z konkretnym zadaniem

| Strona | Co użytkownik widzi najpierw | Kryterium odbioru |
|---|---|---|
| Home | Continue z ostatnim projektem, aktywne sesje, wymagane działania i szybkie tworzenie | Powrót jednym kliknięciem. Pusty profil proponuje pierwszą sesję. Brak martwych skrótów |
| Sessions | Projekt, sesja, stan hosta, ostatnia aktywność. Widoki Open, Saved, Needs attention | Każdy stan ma domyślną akcję i wyjaśnienie. Wyszukiwanie rozróżnia takie same nazwy na dwóch hostach |
| Layouts | Nazwane układy, ostatnia automatyczna migawka i rozwijana historia. Obok schemat podziałów | Rozpoznać układ po proporcjach, nazwach i katalogach. Przywrócić jeden panel lub całość. Pokazać, które procesy zostaną uruchomione ponownie |
| Resources | W `Resources/Budgets/BudgetWindow.cs` i `Resources/Monitoring/ResourcesView.cs` pokazać użycie, żądany budżet, obliczony udział i potwierdzony limit | Przed Apply pokazać różnice i wspólne terminale. Po częściowym błędzie wskazać konkretne pozycje i pozwolić ponowić po odświeżeniu |
| Settings | Appearance, Terminal, Keyboard, Startup & Recovery, Resources, Extensions | Pokazać zakres zmiany, reset sekcji i podgląd. Dla skrótów umożliwić wyszukiwanie po akcji i wykrywanie kolizji |

## 11. Kolejność przekazania do wdrożenia

1. **Pierwszy PR**. W D0 zapisać listę działań z palety, menu, skrótów i nagłówków. D1 plus pierwszy wiersz D4 udostępniają Find, Copy, Paste i powrót na koniec. Sprawdzić fokus, kolizje nazw i zmianę writera. Zakres Desktop bez zmiany protokołu.
2. **Drugi PR**. D2 i widok D4. Najpierw Carbon i Arctic, potem ten sam zestaw prób we wszystkich motywach. Przegląd na małym oknie i 4K. Nie łączyć zmian wyglądu z pomiarem wydajności bez ponowienia bazowej próby.
3. **Równolegle od D0**. D3 zbiera próbki przed optymalizacją. D6 zaczyna od rejestracji sekwencji wejściowych. D5 najpierw prototypuje ograniczoną historię i mierzy koszty, potem wprowadza wersjonowany kontrakt.
4. **Po D1**. D7 i pozostałe działania sesji. Następnie D8. Każda nowa akcja ma jedno wykonanie, opis dostępności i osobną próbę negatywną.
5. **D9**. Powtórzyć scenariusz dnia pracy na opublikowanym Desktop i SessionHost. Uruchomić regresję managed i Native AOT według [VALIDATION](../VALIDATION.md). Osobno ocenić Windows, wygląd, wydajność i odzyskiwanie. Zapisać wersje, środowisko, próbki, zrzuty bez danych prywatnych i nierozwiązane przypadki.

Blokery codziennej pracy to utrata wejścia, wysłanie tekstu do innego procesu, niejawne zakończenie terminala, nadpisanie dobrego zapisu wadliwym, zablokowanie interfejsu i brak drogi powrotu do pracy. Każdy wymaga odtworzenia błędu i próby regresyjnej. Pozostałe odchylenia opisać wraz z zakresem działania.

Po tej ścieżce pozostają oddzielne zadania roadmapy. Należą do nich egzekwowanie szerszych budżetów zasobów, pełne wznowienie rozmów, Ask AL, MCP, Rules, Labs/PULSE, połączenia zdalne, POSIX PTY i dystrybucja na kolejne systemy. Istnienie widoku w makiecie lub operacji demonstracyjnej nie stanowi dowodu wsparcia.
