# Pełna sesja · model pracy po V7

19.12.2026 · kierunek produktu ustalony z użytkownikiem. Szczegóły identyfikatorów i rozmieszczenia są propozycją do prototypu. [Odbiór G2V](AVALONIA-G2V-V4-V7.md) · [Roadmapa](../ROADMAP.md)

**Sesja to całość pracy, którą użytkownik nazywa, otwiera, odłącza i wznawia.** Może zaczynać się od jednego ekranu z pojedynczym terminalem. Dodanie ekranów lub podziałów nie zmienia tożsamości sesji. W UI wystarczy nazwa „Session”. Określenie „pełna sesja” odróżnia ten poziom od dzisiejszego pojęcia sesji terminalowej w kodzie hosta.

[Spójność interfejsu UI-00–12 i odbiór Windows](../evidence/AVALONIA-SESSIONS/UI/results.md)

## Przykład

```mermaid
flowchart TD
 S["Sesja AL"] --> W["Podział ekranów 60 / 40"]
 W --> A["Ekran 1 · Kod"]
 W --> B["Ekran 2 · Testy"]
 A --> P["Podział lewo / prawo"]
 P --> A1["Panel edytora"]
 P --> P2["Podział góra / dół"]
 P2 --> A2["Panel kompilacji"]
 P2 --> A3["Panel logów"]
 B --> Q["Podział paneli góra / dół"]
 Q --> B1["Panel testów"]
 Q --> B2["Podgląd logów"]
 A1 --> T1["Terminal 1"]
 A2 --> T2["Terminal 2"]
 A3 --> T3["Terminal 3"]
 B1 --> T4["Terminal 4"]
 B2 -.-> T3
```

Razem jedna sesja, dwa ekrany, pięć paneli i cztery różne terminale. Ekran testów może pokazywać ten sam strumień logów, bez startu drugiej powłoki. W najprostszym układzie jeden terminal oznacza jeden główny proces powłoki. Programy uruchamiane przez powłokę mogą mieć własne procesy potomne.

| Pojęcie | Rola | Punkt zaczepienia w kodzie |
|---|---|---|
| Sesja | Nazwa, trwałe ID, lista ekranów, aktywny ekran i polityka wznowienia | `src/AL.Desktop/WorkspaceStorage.cs` ma dziś jeden stały WorkspaceId. Potrzebny katalog sesji i osobne ID każdej z nich. |
| Ekran | Logiczny układ paneli z zapamiętanym aktywnym panelem | `src/AL.Workspaces/WorkspaceSnapshot.cs` ma WorkspaceTabSnapshot z ActivePaneId i Root. Proponujemy zachowanie tożsamości ekranu przy zmianie okna. |
| Podział | Rozdziela obszar wzdłuż osi według proporcji. Dzieci mogą zawierać kolejne podziały. | WorkspaceSplitSnapshot, `src/AL.Desktop/WorkspaceLayout.cs` i WorkspaceLayoutView. |
| Panel | Jedno miejsce na ekranie. Pokazuje terminal, obserwuje go lub czeka na ponowne połączenie. | WorkspacePaneSnapshot.Id, WorkspacePaneView, PaneWorkspaceSnapshotMapper. |
| Terminal | Żywy PTY, proces główny i jego drzewo, bufor, generacja hosta, jedno prawo do wejścia | WorkspaceSessionLink(OwnerGeneration, SessionId), SessionController.ActiveWriter i OwnedSession. PID służy wyłącznie do prezentacji. |
| Okno i karta | Sposób pokazania ekranu. Początkowa propozycja to jedna karta na ekran z możliwością przeniesienia do innego okna. | TerminalWindow, WorkspaceTabs. Karty Settings, Resources i Layouts pozostają narzędziami. |
| Migawka | Stan konkretnej sesji w jednym momencie. Wiele zapisów może opisywać tę samą sesję. | WorkspaceSnapshotInfo.Id identyfikuje wersję. WorkspaceId identyfikuje właściciela zapisu. |

## Dwa poziomy podziału

**Split view** pokazuje obok siebie dwa ekrany tej samej sesji. Każdy zachowuje własne drzewo paneli. **Split terminal** dzieli tylko aktywny panel wewnątrz ekranu. Przykładowo ekran Kod zajmuje lewe 60% okna, Testy prawe 40%. Zmiana proporcji w Kod nie przesuwa granicy między ekranami. Powiększenie jednego ekranu i powrót zachowują oba poziomy podziału oraz aktywny panel. Pokazanie dwóch już otwartych ekranów obok siebie nie tworzy żadnego procesu.

Propozycja zapisu S1 obejmuje osobno rozmieszczenie ekranów w oknach (liście wskazują ScreenId) i drzewo paneli każdego ekranu (liście wskazują PaneId). Odczyt starego układu mapuje każdą kartę terminalową na ekran. W S4 po wznowieniu sprawdzamy obie osie, proporcje, aktywny panel i liczbę różnych żywych terminali, a potem przełączamy jeden ekran na pełny widok i wracamy.

## Dwa rzędy kart w Avalonia

Pierwszy rząd pokazuje otwarte sesje bieżącego procesu AL i narzędzia. Aktywna sesja ma wyróżnioną kartę. Kliknięcie innej sesji przywraca jej okno i przenosi fokus. Okna z tym samym WorkspaceId mają jedną wspólną kartę sesji. Nazwa WorkspaceId w obecnym kodzie oznacza sesję użytkownika. Osobna, opcjonalna grupa projektowa Workspace pozostaje propozycją.

Górny pasek ma 34 DIP. Drugi rząd zajmuje 26 DIP i pojawia się od drugiego ekranu w danym oknie. Liczą się ekrany dostępne jako karty, także ukryte. Liczba paneli, terminali i narzędzi nie wpływa na rozwinięcie paska. Numeracja Screen 1, Screen 2 odpowiada menu Split view. Powiększenie jednego ekranu zachowuje dostęp do pozostałych. Po przeniesieniu jednego z dwóch ekranów do osobnego okna oba okna mają po jednym ekranie i zwalniają miejsce zajmowane przez drugi rząd.

| Działanie | Skutek |
|---|---|
| Kliknięcie aktywnej sesji | Powrót z narzędzia do aktywnego panelu |
| Kliknięcie innej otwartej sesji | Aktywacja okna w tym samym procesie AL. Bez żądania przejęcia terminala |
| Kliknięcie ekranu | Zmiana aktywnego ekranu w bieżącym oknie |
| Ctrl+Shift+T lub + New screen | Nowy ekran bieżącej sesji |
| Ctrl+Shift+W | Zamknięcie aktywnego narzędzia lub odłączenie ekranu. Przy ostatnim ekranie można anulować lub zapisać i odłączyć |
| End terminal | Zakończenie wybranego procesu powłoki z procesami potomnymi po potwierdzeniu PID |
| Prawy przycisk na aktywnej sesji | Katalog i tworzenie sesji. Przy jednym ekranie także odłączenie, a przy zwykłym głównym terminalu zakończenie z potwierdzeniem |
| Ctrl+Shift+P → Browse sessions | Katalog trwałych sesji, także odłączonych |

### Explorer i własne nazwy

[Odbiór UI-13–21](../evidence/AVALONIA-SESSIONS/Explorer/results.md) · [wcześniejsza wersja drzewa](../evidence/AVALONIA-SESSIONS/Tree/results.md).

W Explorerze sesja, ekran i panel zajmują po jednym wierszu. Kliknięcie strzałki zwija lub rozwija gałąź bez zmiany terminala. F2 w drzewie pozwala nazwać wybrany element. Nazwa sesji jest wspólna dla jej okien. Nazwy ekranów i paneli są częścią konkretnego zapisu układu v3. Odczyt obejmuje także układy v1 i v2. Własne nazwy nie modyfikują identyfikatorów profili ani danych połączenia. All terminals prowadzi do listy całego hosta.

W palecie poleceń można osobno ukryć karty sesji i ekranów w bieżącym oknie. New screen pozostaje dostępne po ukryciu drugiego rzędu. Przyciski systemowe i narzędzia pozostają na górnym pasku.

### Dalsze prace nad interfejsem

[Odbiór UI-00–12 i lista braków](../evidence/AVALONIA-SESSIONS/UI/results.md) obejmują porównanie katalogu, ustawień, historii, paska bocznego, palety i zasobów. Najpierw należy dopracować zaznaczenia, fokus i menu wąskich paneli.

### Następny etap modelu sesji

1. Rozdzielić w TerminalWindow stan sesji od stanu okna. Przełączanie kilku sesji w jednym oknie wymaga osobnego zestawu kontrolerów, paneli, narzędzi i celów wejścia na sesję. Zachować dotychczasowe identyfikatory oraz możliwość pracy wielookienkowej.
2. Przed podmianą widoku zakończyć edycję i unieważnić opóźnione operacje wejścia. Po podmianie przywrócić aktywny panel i fokus. Próba A → B → A ma zachować PID, rolę piszącego, podziały oraz położenie kursora. Naciśnięcie klawisza podczas zmiany nie może trafić do innej sesji.
3. Dodać bezpośrednie przełączanie sesji skrótem klawiaturowym i test wielu długich nazw przy minimalnej szerokości. Dla sesji z kilkoma oknami udostępnić wybór okna docelowego.

## Zasady interakcji do prototypu

1. **New session** tworzy sesję, pierwszy ekran i jeden terminal według profilu domyślnego. **New screen** dodaje ekran w bieżącej sesji. Nie trzeba wybierać powłoki przy każdym otwarciu.
2. **Split terminal** proponuje nowy terminal albo pokazanie istniejącego. Nowy terminal otrzymuje własny proces i podlega limitom hosta. Kolejny widok istniejącego terminala początkowo obserwuje. Przejęcie zmienia właściciela wejścia wyłącznie dla tego terminala.
3. **Close pane**, **Close screen** i **Detach session** dotyczą widoków. Odłączenie zachowuje działające terminale zgodnie z polityką czasu życia. **End terminal** jest osobną operacją z czytelnym celem. Zbiorcze kończenie sesji wymaga wcześniejszego określenia własności terminali współdzielonych. Nie rozszerzać znaczenia obecnego End session bez tej decyzji.
4. **Resume session** otwiera zapamiętane ekrany i podziały. Dla każdej referencji sprawdza generację i ID. Żywy terminal zachowuje proces. Po utracie hosta dostępny jest układ i jawna akcja startu profilu. Nie uruchamiać tekstu z historii. Przeniesienie ekranu z karty do okna zachowuje ID i aktywny panel.
5. Docelowy sidebar grupuje sesje → ekrany → terminale. Przykład wiersza „AL · 2 screens · 4 terminals”. Liczyć unikatowe żywe referencje. Powtarzające się widoki nie podnoszą liczby terminali. Polecenia i status rozróżniają cel sesji, ekranu, panelu i terminala.

## Kolejność wdrożenia

[Graf S0–S4, przydziały per plik i testy P1–P4](AVALONIA-SESSIONS-S0-S4.md)

| Węzeł | Własność i zależności | Warunek odbioru |
|---|---|---|
| S0 · L | Sprawdzić model osobnych podziałów ekranów i paneli na przykładzie 60 / 40. Ustalić semantykę zamykania i współdzielenia między sesjami. | Zatwierdzony przykład powyżej i przypadek jednej powłoki. |
| S1 · model | Po S0. `src/AL.Workspaces/WorkspaceSnapshot.cs`, WorkspaceSnapshotValidation, WorkspaceSnapshotStore, `tests/Unit/AL.Workspaces.Tests/`. Oddzielić katalog sesji od historii zapisów. | Dwie sesje o niezależnych ID. Migracja odczytu v1 bez utraty zapisów. Automatyczna retencja dotyczy jednej sesji. |
| S2 · widok | Po kontrakcie S1. `src/AL.Desktop/WorkspaceTabs.cs`, TerminalWindow.Tools, TerminalWindow.Panes, SessionOverviewView. | Przeniesienie ekranu między oknami i powrót bez nowego procesu. Zagnieżdżone podziały zachowują proporcje. |
| S3 · zapis i wznowienie | Równolegle z S2 po S1. WorkspaceStorage, TerminalWindow.Snapshots.SaveMainSnapshotAsync i CaptureMainWindow, WorkspaceRestorePlanner.Plan. | Zapis sesji A nie dołącza okien B. Dwie kopie tego samego terminala nie uruchamiają dwóch procesów. Inna generacja daje pusty panel z akcją wznowienia. |
| S4 · L | Po S2 i S3. WorkspaceSnapshotProbe, PaneWorkspaceProbe i ToolNavigationProbe. | Scenariusze 1/1/1/1 oraz 1/2/5/4, izolacja między sesjami, przejęcie, strata hosta, pełna regresja i WindowRecovery. |

Wersja źródłowa po V7 zawiera katalog wielu sesji z osobnymi historiami, ekrany z dwoma poziomami podziału, przenoszenie między oknami i wznowienie obserwatorów. Otwórz Ctrl+Shift+P → Browse sessions → + New session. Ctrl+Shift+T dodaje ekran. W menu strzałki obok + wybierz Split view right i drugi ekran. Katalog Sessions pokazuje zapisany układ. Ctrl+Shift+O pokazuje [drzewo sesji, ekranów i paneli](../evidence/AVALONIA-SESSIONS/Explorer/results.md). All terminals przełącza na listę procesów całego hosta.

[Graf i kryteria odbioru](AVALONIA-SESSIONS-S0-S4.md) · [G1](../evidence/AVALONIA-SESSIONS/S1/results.md) · [Pierwsza wspólna próba S2/S3](../evidence/AVALONIA-SESSIONS/S2/results.md).
