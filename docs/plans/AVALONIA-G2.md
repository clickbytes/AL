# Avalonia G2 · plan wykonawczy M4–M9

**Status · gotowe do przydziału.** G1 zamknięta na Windows x64 na paczce `artifacts/AVALONIA-G1-final`, regresja 8/8. Karty poniżej to praca do wykonania oraz kryteria odbioru. [Raport G1](../evidence/AVALONIA-G1/results.md) · [Graf nadrzędny](AVALONIA-MOCKUP-FLOW.md).

G2 dostarcza pulpit do codziennej pracy. Po uruchomieniu użytkownik może otworzyć PowerShell, podzielić kartę, przełączyć cel klawiatury, zorganizować dwie działające sesje w kartach i oknach, podejrzeć stan, wykonać lokalną komendę i przywrócić zapisany układ. G2 dotyczy Windows x64. Kolejne bramki obejmują Resources, Agents, Extensions, wznowienie procesów dostawców i inne platformy. Sekcja [poza G2](#granice-g2) rozstrzyga sporne przypadki z makiety.

## 1. Przydział i kolejność

```mermaid
flowchart TD
    G1["G1 · odebrana"] --> P0["G2-00 · punkt startowy, oczekiwane zachowania i bazowe próby"]
    P0 --> A1["M4.1 · podział w głównym oknie i klawiatura"]
    A1 --> A2["M4.2 · drag, kolejność i przeniesienie do karty"]
    A2 --> A3["M4.3 · przeniesienie do okna"]
    P0 --> B1["M5.1 · przegląd sesji i domen"]
    B1 --> B2["M5.2 · inspektor i stany połączenia"]
    P0 --> C1["M7.1 · paleta i Commands"]
    A1 --> C1I["M7.1 · integracja z aktywnym panelem"]
    C1 --> C1I
    C1I --> C2["M7.2 · wyszukiwanie w terminalu"]
    P0 --> D1["M8.1 · ustawienia, motywy i profile"]
    D1 --> D2["M8.2 · skróty i trwałość preferencji"]
    A3 --> E["M6 · dwa okna i prawo do pisania"]
    B2 --> E
    A2 --> F1["M9.1 · odwzorowanie układu i podgląd"]
    A3 --> F2["M9.2 · przywrócenie i odporność zapisu"]
    F1 --> F2
    D2 --> F2
    E --> F2
    C2 --> Q["G2-Q · integracja, odbiór i przekazanie"]
    F2 --> Q
    Q --> G2{"G2 · decyzja na podstawie macierzy"}
```

| Fala | Prowadzący | Wykonawca 1 | Wykonawca 2 | Wykonawca 3 |
| --- | --- | --- | --- | --- |
| 0 | G2-00, potwierdzenie zachowań i podział plików | — | — | — |
| 1 | Składa pasek i powierzchnie w głównym oknie, rezerwuje testy współdzielone | M4.1–M4.2 | M5.1–M5.2 jako osobne kontrolki | M7.1 jako osobne kontrolki i adapter celów |
| 2 | Integracja skrótów i przegląd uprawnień | M4.3, potem M6 | M8.1–M8.2 | Integracja M7.1, potem M7.2 |
| 3 | Integracja, przegląd, pełny przebieg G2-Q | M9.1–M9.2 | testy realnych wejść i DPI | recenzja M6/M9 i regresja funkcji równoległych |

Limit to prowadzący i trzech wykonawców. Falę 3 można realizować w mniejszym składzie. Współdzielone `TerminalWindow.cs`, `TerminalWindow.Layout.cs`, `TerminalWindow.Commands.cs`, `TerminalWindow.Chrome.cs` i zmiany w głównych próbach integracyjnych ma wyłącznie ich aktualny właściciel. Domyślnie jest nim prowadzący. Przekazania dokonuje przed edycją. Wykonawcy dostarczają kontrolki/operacje i opis punktu wpięcia. Części klas nie stają się osobnymi właścicielami stanu. M9.1 może równolegle pracować nad czystym odwzorowaniem po odblokowaniu M4.2. Próbę pełnego odtworzenia uruchamia po M6 i M8.

### Pierwsze trzy przydziały

| Agent | Zadanie do przekazania | Własność podczas tej fali | Zwrot do prowadzącego |
| --- | --- | --- | --- |
| Panele | Wykonaj M4.1 na obecnym `WorkspaceLayout`. Zacznij od `PaneWorkspaceWindow.CreatePane` i `WorkspacePaneView`. Dostarcz operację podziału, zmianę fokusu i integrację z kontrolerem dla dwóch sesji. | `WorkspaceTabs.cs`, `WorkspaceLayout*.cs`, `WorkspacePaneView.cs` i testy modelu. Najpierw uzgodnij z prowadzącym kształt wpięcia aktywnego panelu do okna. | Komponent, zaobserwowany wynik Q02/Q03, opis wywołań z ramy, dwa zrzuty i krok odtworzenia błędu. Przejdź do M4.2 dopiero po przejściu ścieżki M4.1 w głównym oknie. |
| Przegląd | Wykonaj M5.1. Wyodrębnij przegląd z obecnego `TerminalWindow.Layout.cs`. Używaj potwierdzonych danych sesji i domen. | Nowa kontrolka przeglądu i jej testy. Istniejące pliki ramy modyfikuje prowadzący. W M5.2 agent przejmuje także `ResourceInspector.cs`. | Ograniczony API kontrolki, zrzut dla trzech sesji i raport stanów Q05. Pokaż, który port ma otworzyć sesję i jak wyświetlić odmowę. |
| Polecenia | Wykonaj niezależną część M7.1. Przygotuj nawigację palety i stan nakładki. Zachowaj istniejący rejestr i przepływ podglądu/wykonania. | `CommandPalette.cs`, `CommandsPanel.cs` i specyficzne testy tych kontrolek. Zmiany w `TerminalWindow.Alc.cs` uzgodnij po wynikach M4.1. | Scenariusze Escape i odmowy, oczekiwane zdarzenia nakładki, propozycja punktu wpięcia celu i zachowanie na zerowej liczbie sesji. Test po integracji musi potwierdzić Q08. |

## 2. G2-00 · punkt startowy

1. Zapisz SHA lub jawny stan wejść checkoutu, numer paczki G1, aktywny pakiet Core i stan SoftwareGraph. Zachowaj istniejące zmiany robocze i dowody G1. Natywne ścieżki w tym planie odnoszą się do głównego `src/`. CodeGraph może zwrócić także ścieżki z zagnieżdżonej kopii `AL/`.
2. Odpal `rtk proxy codegraph status` i `rtk proxy codegraph explore "WorkspaceTabs WorkspaceLayoutView PaneWorkspaceWindow WorkspacePaneView PaneWorkspaceProbe"`. Synchronizuj przy wykrytej nieaktualności istniejącego indeksu. Do weryfikacji konkretnych ścieżek użyj `query`, `callers` lub `impact` dla wymienionych w kartach symboli.
3. Uruchom `rtk proxy node --test docs/mockups/tests/regression.cjs` i szybką próbę Desktop z sekcji 5. Zapisz kod wyjścia i pierwszy nieudany etap. Użyj G1 jako porównania, jeśli lokalny kod zawiera dodatkowe zmiany.
4. W makiecie `docs/mockups/index.html` otwórz kolejno `?start=empty&theme=Carbon`, `?start=working&theme=Carbon`, `?view=settings&theme=Carbon` i `?view=layouts&theme=Carbon`. Dla reszty widoków użyj scenariuszy z kart. Uchwyć wersję pliku oraz wymiary, skalę i motyw. Pasek demonstracyjny używamy do ustawienia scenariusza.
5. Otwórz aktualny Desktop przez `run-debug.ps1`. Zapisz co jest dostępne w głównej ramie, a co dopiero w pomocniczym `PaneWorkspaceWindow`. Oznacz każdy przypadek macierzy jako przechodzi bazowo, luka do wykonania, błąd lub brak środowiska. Wystaw właścicielom kart brief z ID, ścieżkami i oczekiwanym artefaktem.

### Istniejące elementy i reguły integracji

| Obszar | Już w kodzie | Konsekwencja dla G2 |
| --- | --- | --- |
| Rama i karty | `TerminalWindow.Layout.cs` buduje ramę i listę. `WorkspaceTabs` synchronizuje widoki sesji, a `ActiveViewId` jest dziś wyliczane z bieżącej sesji głównego kontrolera. | Po M4 wybór operacji ma wynikać z aktywnego panelu w aktywnej karcie. Sprawdź każdy dotychczasowy konsument `ActiveViewId`, w tym zasoby i rozszerzenia. |
| Układ paneli | `WorkspaceLayout` udostępnia `TrySplit`, `TryMove`, `TrySwap`, `TryResize`, `TryClose`, `TryActivate`, `Neighbor`. Maksymalnie 4 panele, proporcje 10–90. `WorkspaceLayoutView` buduje siatkę. `PaneWorkspaceWindow` ma już osobną ścieżkę 2×2. | Przenieś używalność do podstawowego okna, współdzieląc istniejące drzewo, zasady i widoki. Zachowaj pokrycie starej ścieżki do chwili, gdy próba dotyka nowego wejścia. |
| Sesja | `SessionController` udostępnia create/attach/take/detach/close, `WorkspacePaneView` wiąże terminal z kontrolerem. `OwnedSession` rozstrzyga o writerze i epoce. | Rozdziel identyfikator karty, panelu/widoku, sesji oraz generacji właściciela. PID służy do porównania i prezentacji. |
| Migawki | DTO wspiera okna, karty i drzewa. `PaneWorkspaceWindow.Snapshots.cs` i `PaneWorkspaceSnapshotMapper` obsługują obecny przebieg pomocniczy. | Rozszerz miejsca wywołania i mapowanie. Utrzymaj odczyt starych zapisów, walidację, limity oraz transakcje SQLite. |

**Reguły współdzielone.** Model układu pozostaje wolny od Avalonia, IPC i SQLite. Widoki odczytują stan i wywołują operacje. Koordynacja akcji okna, render, właściciel sesji i zapis mają odrębne odpowiedzialności. Zdarzenie po `await`, w tym opóźniony resize, ma zachować konkretny cel i ponownie zweryfikować jego aktualność. Przełączenie fokusu, podgląd i zmiana układu nie mogą przyznać uprawnień. Dla każdej odmowy zostaw poprzedni stan oraz podaj użytkownikowi przyczynę, którą potwierdził klient lub host.

## 3. Karty wykonawcze

Ścieżki zaczynające się od `TerminalWindow`, `Workspace`, `PaneWorkspace`, `CommandsPanel`, `CommandPalette`, `TerminalView`, `TerminalGrid`, `AttachmentState` lub `SessionController` w tej sekcji są w `src/AL.Desktop/`, jeśli nie podano innego katalogu.

### M4.1 · dwa panele w głównej karcie

**Wejście.** `TerminalWindow.Layout.cs` (`Layout`, `RefreshWorkspace`), `TerminalWindow.Commands.cs` (`NewTabAsync`, `SelectViewAsync`, `WorkspaceKeyDown`), `WorkspaceTabs.cs`, `PaneWorkspaceWindow.cs` (`CreatePane`, `CreateAndSplitAsync`, `SplitAsync`, `Activate`, `MoveFocus`), `WorkspaceLayoutView.cs`, `WorkspacePaneView.cs`. Makieta: `docs/mockups/js/views/panes.js`, `js/views/workspace.js`, `js/app/tabs.js`, `css/panes.css`.

1. Ustal, jak jedna karta wiąże stabilny ID z korzeniem `WorkspaceLayout` oraz aktywnym panelem. Sam wybór karty nie rekonstruuje drzewa. Stan pusty ma działanie **Open terminal** i **Browse sessions** z G1.
2. Podepnij istniejący renderer drzewa pod główną ramę. Wprowadź dostępne myszą i klawiaturą **Split right** i **Split down**. Użyj wyboru profilu i aktualnej ścieżki przyjęcia hosta do nowej sesji. Zatwierdź zmianę układu po poprawnym przyjęciu i powiązaniu panelu. Jeśli host odmówi, widoczny układ pozostaje poprzedni. Jeśli cel zniknie po przyjęciu, użyj jawnej ścieżki odzyskania sesji w przeglądzie i daj komunikat o wyniku.
3. Pokaż aktywny panel i rolę także tekstem. Przełączaj panel kliknięciem i `Ctrl+Alt+strzałka`. `Ctrl+Tab` i `Ctrl+Shift+Tab` wybierają kartę. Powrót do karty przywraca ostatni ważny aktywny panel. Po usunięciu celu wybierz deterministycznego sąsiada lub pusty ekran. Sprawdź, że polskie znaki wpisywane przez AltGr trafiają do PTY i nie wyzwalają nawigacji.
4. Sprawdź bieżący `WorkspacePaneView.QueueResize` i `ResizeAsync`. Przeciągnięcie separatora zmienia geometrię właściwych paneli. Tylko aktywna dzierżawa pozwala wysłać resize hostowi. Zachowaj bieżące ograniczenia drzewa i mechanizm współdzielenia zmian geometrii.
5. Przebieg w podstawowym oknie: A = PowerShell, B = niezależna powłoka. Zapisz ID/generację/PID. Wyślij różne markery Unicode po zmianie fokusu; każdy ma trafić tylko do swojego panelu. Sprawdź oba kierunki podziału, zmianę rozmiaru, cztery panele, odmowę piątego i odmowę przyjęcia sesji. Sprawdź małe okno 740 × 440 DIP, pełny ekran i powrót.

**Dowód.** Rozszerzenie `PaneWorkspaceProbe.cs` lub próba przechodząca po tych samych wejściach głównego okna. Kryterium obejmuje działanie na prawdziwym hoście, dwa PID-y, tablicę celów wejścia i dwa zrzuty. To pierwszy artefakt do pokazania przez `run-debug.ps1`.

### M4.2 · przeciąganie i przeniesienie do karty

**Wejście.** M4.1. `WorkspaceLayout.TrySwap/TryMove/TryClose`, `WorkspaceLayoutView.ShowLayout`, `WorkspaceTabs`. Makieta: `docs/mockups/js/app/tabs.js` (`swapPanes`, `paneToTab`, `closePane`), `js/views/panes.js`.

1. Drag z nagłówka panelu na nagłówek drugiego wykonuje swap. Drag z treści terminala nadal zaznacza tekst. Sam panel, nieprawidłowy cel, puszczenie poza obszarem, Escape i utrata capture pozostawiają poprzednie drzewo. Dodaj dostępną z klawiatury akcję równoważną.
2. **Move to new tab** przenosi istniejące powiązanie. Przygotuj docelową kartę i nowy korzeń, dopiero potem zmień źródło. Gdy wychodzi ostatni panel, usuń pustą kartę albo wróć do ekranu startowego. Źródło i cel powinny mieć jeden spójny wynik przy powtórnym kliknięciu lub zmianie celu.
3. Utrzymaj PID i identyfikator sesji przy swap, zmianie kolejności, przejściu do karty i powrocie. Sprawdź, czy akcje dołączania i zamykania karty pracują na właściwym ID. Operacja zmiany układu nie wykonuje **End session**.
4. Testuj 2×2, zamianę w obrębie grupy i między gałęziami, ruch ostatniego panelu z karty, anulowanie, kliknięcie ponowne i ograniczenie geometrii. Zaznacz aktywny panel przed i po. Uzupełnij `tests/Unit/AL.Desktop.Tests/WorkspaceLayoutChecks.cs` o testy brakujących przypadków przejścia stanu, a próbę runtime o wynik po operacji w głównej ramie.

### M4.3 · przeniesienie do drugiego okna

**Wejście.** M4.2. `TerminalWindow.Commands.cs`, `PaneWorkspaceWindow.cs`, `WorkspacePaneView.cs`, `SessionController.AttachAsync/DetachAsync`. Makieta: `docs/mockups/js/app/windows.js` (`newWindow`, `paneToWindow`, `closeWindow`, `openWindow`).

1. Pokaż operację **Move to new window** w menu panelu. Pozyskaj widok tej samej sesji w oknie docelowym i poczekaj na potwierdzone powiązanie. Przy niepowodzeniu otwarcia lub dołączenia zachowaj źródło. Pozyskany widok bez zakończonego transferu odłącz w sposób zgodny z aktualną rolą.
2. Po sukcesie usuń stary widok z układu i zwolnij jego powiązanie. Nowe okno przedstawia rolę potwierdzoną przez host. **Take control** jest osobną akcją. Zamknięcie ostatniej karty, okna docelowego podczas transferu i odłączenie właściciela mają osobne ścieżki.
3. Dowód: ten sam PID, jedna sesja na liście, drugie okno działające w głównej ramie, brak podwójnego widoku po udanym transferze i opcja powrotu przez przegląd. Zapisz przebieg, w którym cel przestaje odpowiadać przed potwierdzeniem transferu.

### M5.1 · przegląd sesji i domen

**Wejście.** Niezależne od layoutu po G2-00. `TerminalWindow.Layout.cs` (`sidebar`, `SessionButton`, `RefreshWorkspace`), `TerminalWindow.Domains.cs`, `SessionController.ReadDomainsAsync`. Makieta: `docs/mockups/js/views/sidebar.js`, `js/views/workspace.js`, `js/app/sessions.js`.

1. Zbuduj włączany przegląd względem obecnego **Overview** i ekranu startowego. Zwarty wiersz zawiera nazwę/profil, stan i informację o roli albo odłączeniu. Grupuj według danych domeny dostępnych na hoście. Pokaż nieznane przypisanie jawnie. Zachowaj wybór wiersza po odświeżeniu po ID; sortowanie nie przenosi fokusu na inny wiersz.
2. Oddziel zaznaczenie wiersza od przyłączenia, przejęcia i zakończenia. **Browse sessions** działa także bez otwartego terminala. Wejście do sesji z listy stosuje bieżący kontrakt attach. Po zamknięciu przeglądu wróć do ważnego celu wejścia.
3. Dowód: trzy sesje w co najmniej dwóch domenach, zmiana stanu podczas otwartego przeglądu, powrót do tej samej sesji po zamknięciu i ponownym otwarciu widoku. Dołącz zrzut samego terminala i włączonego przeglądu oraz próbę bez myszy.

### M5.2 · inspektor stanu sesji

**Wejście.** M5.1. `ResourceInspector.cs` (`ShowAsync`), `TerminalWindow.Resources.cs`, `SessionController.ReadResourcesAsync`, `AttachmentState.cs`. Makieta: `docs/mockups/js/views/inspector.js`; zdarzenia **Second window takes over**, **Host stops answering** i **Host answers**.

1. Pokaż sesję wybraną do inspekcji, profil, PID i potwierdzony stan łączności/roli. Przy wyborze nowego celu lub zmianie generacji odrzuć spóźniony odczyt poprzedniego celu.
2. Rozróżnij aktywnego piszącego, obserwatora, sesję odłączoną od danego widoku, niedostępnego hosta i zakończoną sesję. Brak danych zużycia to stan nieznany. Ostatni pomiar można zachować z etykietą czasu i braku aktualności.
3. Jeżeli istniejąca edycja CPU jest dostępna z inspektora, utrzymaj warunek tego samego celu i aktualnego writera także przy wywołaniu z Commands. G2 nie rozszerza katalogu limitów.
4. Dowód: przełączenie od A do B podczas zaległego odczytu, utrata roli na otwartym inspektorze, utrata hosta oraz zakończenie sesji. Osobno sprawdź brak zapisu z UI obserwatora.

### M6 · dwa okna, dzierżawa, odłączenie i zakończenie

**Wejście.** M4.3 i M5.2. `SessionController.TakeAsync/AttachAsync/DetachAsync/CloseAsync/WriteAsync/ResizeAsync`, `AttachmentState.Apply`, `src/AL.SessionHost/OwnedSession.cs` (`WithWriterAsync` i obsługa żądań), `PreviewProbe.cs`, `LifecycleProbe.cs`. Makieta: `docs/mockups/js/app/windows.js`, `js/app/sessions.js`, `js/views/panes.js`.

1. W dwóch rzeczywistych oknach otwórz tę samą sesję S i dodatkową niezależną T. A pisze do S, B obserwuje. B świadomie wybiera **Take control**. Potwierdź nową rolę na obu oknach i zachowanie ID/PID S.
2. Zweryfikuj, że spóźnione wejście, wklejenie lub resize z A nie docierają do S po utracie dzierżawy. A nadal widzi wyjście. T nie zmienia roli i pozostaje responsywna. Zmiana koloru lub fokusu jest informacją o stanie, a odmowę sprawdza istniejący host.
3. Zamknij okno obserwatora, potem osobno odłącz i ponownie otwórz widok piszącego. Proces trwa, reattach odnajduje S po tej samej generacji. Jawne **End session**, wykonane z poprawną dzierżawą po potwierdzeniu, kończy S i aktualizuje pozostałe widoki. Przy zmianie ról podczas dialogu pokaż odmowę i zachowaj proces.
4. Użyj istniejącego testu klienta/hosta lub próby w tym samym harnessie do potwierdzenia aktualnej walidacji `stale_epoch` i `observer`. Odrębnie w nowym UI potwierdź, że akcja nie zmienia sesji. Raport ma pokazać role, identyfikatory i wynik, bez historii poleceń użytkownika. Dodaj przebieg z utratą hosta, który nie uruchamia zamiennej sesji.

### M7.1 · paleta i Commands pod wspólną ramą

**Wejście.** `CommandPalette.cs`, `CommandsPanel.cs`, `TerminalWindow.Alc.cs` (`OpenAlc`, `AlcTarget`, `RestoreAlcFocus`), `TerminalWindow.Commands.cs` (`Commands`, `TogglePalette`), `src/AL.Commands/CapabilityRegistry.cs`, `AlcDispatcher.cs`, `AlcHistory.cs` w tym samym katalogu. Makieta: `docs/mockups/js/views/palette.js`, `js/views/commands.js`, `js/app/catalogue.js`.

1. Paleta wyszukuje akcje i sesje. Commands korzysta z istniejącego parsera, rejestru, podglądu, wykonania i historii. Powiąż wspólne operacje z tym samym routerem GUI i rejestrem wtedy, gdy podlegają istniejącej deklaracji. Zachowaj bieżące znaczenie historii i jej czyszczenia.
2. Obie powierzchnie są nakładkami. Ich otwarcie/anulowanie nie zmienia wymiarów siatki ani drzewa. Tekst wpisywany w nakładce nie trafia do PTY. Escape zamyka aktualną nakładkę, a fokus wraca do zapamiętanego ważnego panelu. Przy braku celu pokaż ograniczone akcje i bezpieczny fokus.
3. Przechwyć nazwany cel i jego rewizję przy otwarciu lub podglądzie, pokaż go w UI. Wykonanie rozwiązuje ten sam cel i potwierdza jego aktualność, także dla wartości wymagających writera. Zmiana karty, roli albo usunięcie celu po podglądzie mają jawny wynik. Zmiana fokusu nie przekierowuje zatwierdzonej operacji do innego panelu.
4. Dowód: szybkie otwórz/anuluj, pusty wynik, obsługa Tab/Enter/Escape, brak zmiany siatki, udany styl na jawnym panelu, odmowa ustawienia CPU po utracie writera oraz historia ograniczona do obecnych operacji AL. `AL.Commands.Parser.Tests`, `AL.Commands.Registry.Tests` i `PreviewProbe.cs` stanowią bazę.

### M7.2 · znajdowanie tekstu w terminalu

**Wejście.** M7.1 i działający fokus panelu. `TerminalView.cs` (`Show`, `Scroll`, `Render`), `TerminalGrid.cs` i kontrakt dostępnej ramki terminala. Makieta: `docs/mockups/js/views/finder.js`, `js/app/shortcuts.js`, wejście `Ctrl+Shift+F`.

1. Inwentaryzuj, które wiersze dostępne są w kliencie i w istniejącej historii hosta. Zaimplementuj wyszukiwanie odczytu dla jednego panelu po dostępnych wierszach. Jeżeli dostępny jest tylko ograniczony fragment, nazwij zakres w UI i raporcie. W przypadku rzeczywistej luki kontraktu zaznacz brak pełnego pokrycia M7 dla G2.
2. Obsłuż pusty tekst, brak trafień, następne/poprzednie, anulowanie oraz Unicode. Dla zmiany ramki wynik odświeża się lub czyści w oparciu o faktyczny bufor. Skok i podświetlenie są lokalne; odczyt ma działać dla obserwatora. Zamknięcie oddaje fokus i standardowe sterowanie przewijaniem.
3. Dowód: dwa panele o różnych wynikach, wyszukiwanie tekstu poza aktualnym viewportem w obsługiwanym zakresie, Unicode, zamknięcie panelu podczas wyszukiwania, obserwator i brak przesłania zapytania do PTY.

### M8.1 · ustawienia wyglądu i profili

**Wejście.** `TerminalWindow.Theme.cs` (`InitTheme`, `ChooseTheme`, `CommitTheme`), `TerminalTheme.cs`, `TerminalWindow.Profiles.cs`, `TerminalWindow.Domains.cs`, `TerminalWindow.Alc.cs` (`SetAlcFontSize`). Makieta: `docs/mockups/js/views/settings.js`, `js/app/appearance.js`. [Obecny kontrakt stylu](IT-0012-R1.md).

1. Zbuduj jedno wejście **Settings** do dotychczasowych operacji. Temat okna i font panelu pokazują zakres. Gdy potrzebna jest preferencja domyślna, dotyczy nowych okien lub paneli zgodnie z podpisem. Zmiana fontu przechodzi przez jeden mechanizm metryk; odczyt z Commands ma się zgadzać ze stanem UI.
2. Zachowaj osiem motywów `Carbon`, `Midnight`, `Arctic`, `Forest`, `Ember`, `Paper`, `Contrast`, `OLED`. Podgląd i anulowanie przywracają ostatnią zatwierdzoną wartość. Sprawdź stany piszący/obserwator/brak hosta oraz widoczny fokus.
3. Domyślna powłoka i dostępna domena są wybierane z możliwości hosta i mają wpływ na następne utworzenie sesji. Dla usuniętego profilu/domeny pokaż niedostępność; użyj dotychczasowej jawnej ścieżki wyboru automatycznego lub ręcznej korekty. Nie uruchamiaj zastępczej powłoki po cichu, gdy użytkownik wybrał konkretną.
4. Dowód: niezależne dwa okna, osiem motywów, ustawiony profil rzeczywistej nowej sesji, anulowany podgląd, zasoby i profile niedostępne. Weryfikuj po ponownym otwarciu ustawień.

### M8.2 · skróty i zapis preferencji

**Wejście.** M8.1. `TerminalWindow.AlcShortcuts.cs`, `TerminalWindow.Commands.cs` i routing M4/M7. Makieta: `docs/mockups/js/domain/keymap.js`, `js/app/shortcuts.js`, `js/views/settings.js`.

1. Zbierz w jednej tabeli akcję, bieżący natywny skrót, propozycję makiety, kontekst i właściciela. Aktualnie natywnie Commands ma domyślnie `Ctrl+Shift+Space`, a paleta `Ctrl+Shift+P`. Zachowaj dotychczasowe skróty przy pierwszym uruchomieniu. Sprawdź kolizję ze skrótami okna, panelem przechwytującym dane, dialogiem i kluczami wysyłanymi do PTY.
2. Odrzuć konflikt przed zatwierdzeniem. Wspieraj wyłączenie konfigurowalnych skrótów i dostęp przez menu. Zapisuj jedynie zatwierdzone domyślne preferencje. Przed wyborem formatu zinwentaryzuj istniejący zapis; rozdziel preferencje użytkownika od migawki okna. Dla nowego DTO stosuj jawne metadane AOT i waliduj wartości przed użyciem.
3. Sprawdź restart głównej aplikacji, nieznany profil, brak pliku nowych ustawień, niezgodną wersję lub uszkodzone dane i nieudany zapis. Poprzednia poprawna wartość na dysku pozostaje odczytywalna w razie błędu; UI podaje stan. Także po restarcie użytkownik może przywrócić domyślne skróty.
4. Dowód: tabela skrótów, próba ich faktycznego użycia w oknie i terminalu oraz zapis/ponowny odczyt na nowej instancji z izolowanymi ustawieniami.

### M9.1 · migawka i podgląd

**Wejście.** M4.2. `PaneWorkspaceSnapshotMapper.cs` (`Capture`, `Restore`), `PaneWorkspaceWindow.Snapshots.cs` (`CaptureSnapshot`, `SaveNamedAsync`, `SaveAutomaticAsync`), `WorkspaceStorage.cs`, `WorkspaceSnapshotDialog.cs`. Model: `src/AL.Workspaces/WorkspaceSnapshot.cs`, `WorkspaceSnapshotValidation.cs`, `WorkspaceSnapshotStore.cs` w tym samym katalogu. Makieta: `docs/mockups/js/views/layouts.js`, `js/app/layouts.js`.

1. Odwzoruj tożsamość okna i karty, aktywny panel, drzewo i proporcje, motyw okna, metadane profilu oraz dozwolone powiązanie sesji `OwnerGeneration + SessionId` na istniejący DTO. Zachowaj zatwierdzony zakres pól. Migawka nie przechowuje treści terminala, historii wpisów ani dzierżawy pisania.
2. Pokaż listę zapisów automatycznych i nazwanych, czas, podgląd drzewa i wybór całości lub panelu. Sama lista, podgląd i anulowanie nie otwierają sesji. Błędne lub nieznane dane mają odrębny stan od pustej listy.
3. Sprawdź round-trip jednej karty G1, dwóch kart, 2×2, różnych motywów okien, brakującego aktywnego panelu i poprzedniego formatu obsługiwanego przez aplikację. Zakres okien waliduj ponownie w M9.2 po M4.3.
4. Dowód: `tests/Unit/AL.Workspaces.Tests`, test mapowania po obu stronach i zrzut podglądu. Przy błędnym drzewie podaj zachowanie, które zachowuje ostatni poprawny zapis.

### M9.2 · odtworzenie i błąd zapisu

**Wejście.** M9.1, M4.3, M6 i M8.2. `PaneWorkspaceWindow.Snapshots.cs` (`RestoreLayout`, `MarkSnapshotDirty`, `StartSavedProfileAsync`), `WorkspaceSnapshotProbe.cs`, `src/AL.Workspaces/WorkspaceRestorePlanner.cs`. Makieta: **Close the window**, **Host stops answering**, **Restart Windows**, **Disk fills up**.

1. Użyj planera do rozróżnienia `Unbound`, `AttachAvailable`, `Closed`, `Interrupted`, `Unknown`. Ta sama generacja i żywa sesja to ponowne dołączenie, z zachowaniem PID i roli nadanej przez host. Nowa generacja lub zakończony proces daje placeholder z wyjaśnieniem. Nieznany wynik pozostawia stan do ponownego jawnego sprawdzenia.
2. Użyj przywracania całości i jednego panelu. Przy częściowym błędzie zachowaj pozostałe ważne widoki i podaj wynik każdego nieodtworzonego panelu. Brak procesu może zaoferować jawny **Start saved profile**, który tworzy nową sesję. Akcja respektuje dostępność profilu i przyjęcie do domeny.
3. Podepnij automatyczny zapis do zatwierdzonych zmian układu. Zachowaj debounce, ograniczenia i transakcje w obecnym store. Wymuś błąd zapisu na testowej bazie przy użyciu `tests/Unit/AL.Workspaces.Tests/SqliteFailureChecks.cs`; poprzednią migawkę odczytaj na nowo po awarii. Po odzyskaniu możliwości zapisu wykonaj kolejny zatwierdzony zapis.
4. Odbierz rzeczywisty restart GUI z żywym właścicielem oraz osobno zastąpioną generację. Potwierdź pełny kształt i dwie różne sesje rozpoznane po ID/PID. Błąd zapisu i brak właściciela w raporcie mają osobne kroki. Zachowaj test jednostkowy SQL i natywny `--snapshot-probe` dla głównego okna.

## 4. Macierz G2-Q

Każdy wiersz ma mieć raport z tej samej paczki Native AOT, zapis środowiska i status **PASS / FAIL / BLOCKED**. Dowód ma odpowiadać kolumnie „sprawdzenie”. Numery kierują do karty posiadającej szczegóły.

| ID | Sprawdzenie | Oczekiwany wynik | Źródło dowodu |
| --- | --- | --- | --- |
| Q01 | Start bez sesji, nowa karta, F11, wyjście z pełnego ekranu | Działające wejścia G1 i jedna rzeczywista sesja | `preview`, ręczne |
| Q02 | Dwa oraz cztery panele, obie osie, odmowa piątego | Przewidywalny układ, brak dodatkowej sesji przy odmowie | `workspace-probe`, test modelu |
| Q03 | Splitter, fokus, wąskie okno, marker Unicode | Właściwa siatka i odbiorca, PID-y bez zmian | Natywny probe i DPI |
| Q04 | Drag, anulowanie, przeniesienie do karty i drugiego okna | Spójny układ albo brak efektu; ciągłość sesji | Probe plus rzeczywiste wejście |
| Q05 | Przegląd, zmiana wyboru, nieznany stan i utrata połączenia | Czytelne stany i brak danych B opisanych jako dane A | Probe i zrzut |
| Q06 | A/B, przejęcie, stare wejście/resize, niezależna T | Po przejęciu jeden writer; T odpowiada | Przebieg M6 i WindowRecovery |
| Q07 | Odłącz, wróć, zakończ po potwierdzeniu | Ten sam PID po powrocie; odrębny skutek **End session** | M6, regresja G1 |
| Q08 | Paleta, Commands, historia i odmowa po zmianie celu lub roli | Jedna nawigacja, siatka i stan bez zmian po anulowaniu | `preview`, testy Commands |
| Q09 | Znajdowanie w panelu, Unicode, brak wyniku, obserwator | Trafienia z opisanym zakresem i brak wejścia do powłoki | Przebieg M7.2 |
| Q10 | Motywy, profil, konflikt skrótów, restart | Poprawny zakres i odczyt zapisanych preferencji | M8 i test klawiatury |
| Q11 | Pełne i częściowe odtworzenie, ten sam/wymieniony właściciel | Żywe sesje wracają, utracone dają placeholder | `snapshot-probe` i SQLite |
| Q12 | Błąd zapisu i kolejny poprawny zapis | Ostatnia poprawna kopia nadaje się do odczytu | `SqliteFailureChecks`, raport M9 |
| Q13 | 740 × 440 DIP, 1920 × 1050 referencji, skale 100/150/200%, dwa fizyczne DPI jeśli dostępne | Widoczne podstawowe akcje i etykiety, czytelny fokus oraz poprawna siatka | DesktopDpi, zrzuty, fizyczna próba opisana oddzielnie |
| Q14 | Pełna regresja bieżącej paczki, Windows Recovery | 8/8 bez pomijania oraz wynik WindowRecovery | `summary.json`, raport Recovery |

**Ręczna sekwencja dla recenzenta.** Otwórz główne okno, utwórz A, podziel na B, przesuń separator i napisz inne polecenie w każdym panelu. Zamień nagłówki drag, przenieś B do karty i potem do drugiego okna. Otwórz w pierwszym oknie przegląd i podepnij B jako obserwatora, następnie przejmij B w jednym wybranym oknie. Otwórz paletę, Commands, wyszukiwanie i sprawdź Escape. Zapisz układ, zamknij GUI, przywróć układ i potwierdź te same PID-y. Na oddzielnej instancji powtórz odtworzenie bez poprzedniego właściciela. Wykonaj kluczową sekwencję klawiaturą i myszą. Symulacja DPI, programowe zdarzenia Avalonia i próba na fizycznych monitorach mają osobne wiersze raportu.

## 5. Polecenia i dowody

Z katalogu głównego, przy skonfigurowanych zależnościach zgodnie z [README](../../README.md#build-from-source). W powłoce PowerShell uruchamiaj tylko testy dotyczące bieżącej karty. Prowadzący uruchamia wszystkie poniższe po integracji. Każde polecenie oceniaj według kodu wyjścia.

~~~powershell
rtk proxy dotnet run --project tests/Unit/AL.Desktop.Tests -c Release
rtk proxy dotnet run --project tests/Integration/DesktopDpi -c Release
rtk proxy dotnet run --project tests/Unit/AL.Commands.Parser.Tests -c Release
rtk proxy dotnet run --project tests/Unit/AL.Commands.Registry.Tests -c Release
rtk proxy dotnet run --project tests/Unit/AL.Workspaces.Tests -c Release
rtk proxy node --test docs/mockups/tests/regression.cjs
rtk proxy python -B -m unittest discover -s tools/r02
~~~

Szybkie uruchomienie prototypu w świeżej paczce `rtk proxy powershell.exe -NoProfile -File .\run-debug.ps1`. Odbiór dotyczy świeżej paczki w trybie Release. Użyj domyślnego przypiętego Core albo dodaj `--core <pełna ścieżka>` do publikacji. Katalogi raportów muszą być nowe.

~~~powershell
$stage = Join-Path $PWD ("artifacts/AVALONIA-G2-" + [guid]::NewGuid().ToString("N"))
$report = Join-Path $env:TEMP ("AL-g2-regression-" + [guid]::NewGuid().ToString("N"))
rtk proxy python -B tools/r02/publish.py $stage --tests
if ($LASTEXITCODE -ne 0) { throw 'G2 build failed' }
rtk proxy python -B tools/r02/regression.py $stage $report
if ($LASTEXITCODE -ne 0) { throw 'G2 regression failed. See reports.' }
rtk proxy python -B tests/Integration/WindowRecovery/run.py (Join-Path $stage 'lab')
if ($LASTEXITCODE -ne 0) { throw 'G2 WindowRecovery failed' }
~~~

`summary.json` ma osiem wykonanych scenariuszy `self-test`, `probe`, `preview`, `vim-probe`, `workspace-probe`, `snapshot-probe`, `cli-probe`, `extension-probe`. Gdy obecna próba testuje wyłącznie pomocnicze okno, karta ma rozszerzyć próbę lub dostarczyć odrębny raport głównego okna z tej samej wersji funkcji. Dowód dodatni wymaga zaobserwowanego skutku, np. marker jest w ramce właściwego panelu. Dowód odmowy wymaga potwierdzenia, że stan pozostał poprzedni.

Dla utrzymania ciągłości zapisz raport w `docs/evidence/AVALONIA-G2/results.md` oraz dowody z macierzy pod tym katalogiem po ich zebraniu. Duże lokalne artefakty wskazuj ścieżką i manifestem. Szablon wyniku karty:

~~~text
Karta / właściciel:
Zakres / pliki:
Stan wejść (SHA lub manifest) / paczka:
Wykonane polecenia / kody wyjścia:
Macierz: ID, scenariusz, zaobserwowany wynik, dowód:
Błędy i ograniczenia (w tym środowiskowe):
Następny krok / plik do otwarcia / symbol:
~~~

Prowadzący przed zamknięciem porównuje wynik z wymaganiami M4–M9, zamyka recenzję, zapisuje ograniczenia i wystawia aktualny handoff SoftwareGraph. Użyj obecnego [odczytu handoffu](../../README.md#resume-development-with-softwaregraph) i [procedury SoftwareGraph](../SOFTWAREGRAPH.md). Handoff ma wskazać tę kartę/sekcję, potwierdzoną paczkę i pierwszy niezamknięty wiersz macierzy. Gdy środowisko blokuje Q13, raport rozdziela zakres automatyczny i fizyczny. Odbiór częściowy podaje dokładny zakres; nie odpowiada pełnej bramce G2.

## Granice G2

- **Linux/macOS:** skrypty Bash uruchamiają wersję Windows. Natywny Linux ma osobną pracę platformową IT-0021. GUI G2 korzysta z aktualnego wyboru powłoki i hosta.
- **Uprawnienia:** G2 sprawdza lokalne przejęcie sesji. Zatwierdzanie Agent access, polityka urządzeń i zdalne połączenia są w M15/M17. Dla edycji istniejącego limitu sesji obowiązuje ten sam warunek writera z inspektora i Commands. Nowe globalne/domenowe budżety trafiają do M13 po odbiorze backendu.
- **Odtworzenie:** G2 przywraca wygląd, metadane i powiązanie z procesem, który nadal istnieje. Po utracie procesu stosuje placeholder i jawny start profilu. AutoResume prowadzone przez adaptery należy do M14.
- **Widoki dalsze:** Ask AL, Rules, Labs, Connections i ewentualne Activity mają własne bramki w [grafie nadrzędnym](AVALONIA-MOCKUP-FLOW.md).
