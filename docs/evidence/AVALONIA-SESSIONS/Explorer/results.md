# Explorer i dwa poziomy kart · Avalonia na Windows

[Model sesji](../../../plans/AVALONIA-SESSIONS.md) · [Poprzednie drzewo](../Tree/tree.png) · [Układ po wznowieniu](resume.png)

## Osiem ekranów

![Osiem uruchomionych powłok i automatycznie rozwinięta gałąź](eight.png)

Jedna sesja, osiem ekranów i panel aktywnego ekranu zajmują 10 wierszy po 26 DIP. Inne ekrany można rozwinąć bez zmiany fokusu terminala. All terminals prowadzi do osobnej listy połączeń hosta wraz z Host capacity.

## Dwa ekrany, pięć paneli i cztery procesy

![Explorer po nazwaniu ekranu Backend i panelu Runner](named.png)

Wskaźnik ×2 przy nazwie ekranu oznacza dwa panele. RO identyfikuje obserwatora. Podpowiedź wiersza zawiera profil, PID i rolę. Własna nazwa dotyczy widoku terminala. Ten sam proces może mieć różne nazwy w dwóch panelach.

## Zakres zmian i weryfikacja

| Etap | Zachowanie | Punkty wejścia w src/AL.Desktop |
|---|---|---|
| UI-13–14 | Górny pasek grupuje sesje i narzędzia. Plus przy kartach sesji tworzy sesję. New screen trafia do drugiego rzędu, jeśli jest widoczny. Paleta pozwala niezależnie ukryć i przywrócić każdy zestaw kart. | TerminalWindow.Chrome, TerminalWindow.SessionTabs, TerminalWindow.Commands |
| UI-15–16 | Explorer pokazuje sesje otwarte w tym procesie. Wybór gałęzi innego okna aktywuje odpowiednie okno. Rozwinięcia ręczne są lokalne dla okna. Automatyczne rozwinięcie podąża za aktywnym panelem. | TerminalWindow.Overview.AppendScreenNodes, SessionOverviewView.RenderNodes |
| UI-17–18 | F2 w drzewie, menu kontekstowe i komendy Rename. Nazwa sesji trafia do katalogu. Zapis ekranu i panelu zawiera opcjonalne displayName. Wznowienie przywraca nazwy razem z geometrią. | TerminalWindow.Explorer, TerminalWindow.Snapshots, PaneWorkspaceSnapshotMapper, WorkspaceSnapshotDialog |
| UI-19 · częściowo | Domyślna nazwa ekranu wynika z kolejności. Domyślna etykieta panelu pochodzi z profilu lub identyfikatora dostawcy. SessionInfo nie udostępnia bieżącej ścieżki ani procesu pierwszoplanowego w powłoce. Automatyczne nazwy z tych danych pozostają otwarte. | WorkspaceStyle.ProfileLabel, TerminalWindow.SessionTabs.ScreenTitle |
| UI-20 | Usunięto stałe akcje zakończenia i odłączenia z dołu drzewa. Nagłówek zachowuje ostrzeżenia i status obserwatora. Pasek stanu wskazuje cel wpisywania. | TerminalWindow.Layout, TerminalWindow.InputBar, PaneHeader |
| UI-21 | Próby funkcjonalne i przegląd zrzutów poniżej. | PaneWorkspaceProbe.Screens, WorkspaceSnapshotProbe.NewSession, PreviewProbe |

## Próby

- [D1–D4 i testy narzędzi](quick.txt). Skale 100%, 125%, 150% oraz 200% przy 740 × 440 DIP, rozwijanie i zwijanie gałęzi, przejście do listy hosta, odczyt v1 i v2, zapis i odczyt v3 oraz odrzucenie nazwy wielowierszowej.
- [Windows Native AOT](summary.json) 8/8 i [WindowRecovery](WindowRecovery.txt) PASS. [Widok z jednym ekranem](single.png).
- [Osiem powłok](snapshot.txt). Izolowany host, osiem różnych PID, zmiana ekranu bez dodatkowego procesu. [Dwie sesje](sessions.png).
- [Próba interakcji](workspace.txt). Ukrycie i przywrócenie obu poziomów kart, F2 na ekranie i panelu, przełączenie między ekranami, ruch do innego okna i powrót, wznowienie nazw oraz weryfikacja [powiązań procesów](bindings.txt).

## Ograniczenia

Nowe zapisy używają formatu v3. Starsze aplikacje mogą je pominąć i otworzyć wcześniejszy zgodny układ. Struktura bazy SQLite jest bez zmian. Testy sterują kontrolkami Avalonia. Nie badano fizycznego przenoszenia między monitorami. Otwarte sesje zachowują osobne okna. [Wcześniejsza niestabilność przy limicie połączeń](../UI/results.md) pozostaje osobnym zagadnieniem.
