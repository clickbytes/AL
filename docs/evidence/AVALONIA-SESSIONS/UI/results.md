# Spójność interfejsu · AL Desktop na Windows

19.12.2026 · [Graf UI-00–12 i odpowiedzialność za pliki](plan.md) · [Model sesji](../../../plans/AVALONIA-SESSIONS.md)

## Co zobaczy użytkownik

[Start](start.png) → [dwa ekrany, pięć paneli](two-rows.png) → [te same panele po wznowieniu](restored.png). Karta sesji pokazuje liczbę ekranów. W drugim rzędzie widać liczbę paneli na ekranie. Po wznowieniu terminale pozostają w trybie obserwatora do przejęcia kontroli.

Wybór innej otwartej sesji nadal aktywuje jej okno. Ctrl+Shift+W zamyka aktywne narzędzie lub odłącza ekran. End terminal wymaga potwierdzenia zakończenia konkretnego procesu. [Inspector obserwatora](inspector.png) wyjaśnia, dlaczego nie można zmienić limitu CPU. [Commands](commands.png) pokazuje cel operacji.

## Porównanie z wcześniejszą paczką Rows

Zrzuty pochodzą z natywnej aplikacji. Kliknij obraz, aby otworzyć go w pełnym rozmiarze. PID i nazwa sesji zależą od próby.

| Widok | Przed | Po |
|---|---|---|
| Nawigacja po ekranach i żywych terminalach | [![Przed](before-sidebar.png)](before-sidebar.png) | [![Po](sidebar.png)](sidebar.png) |
| Katalog z podglądem układu | [![Przed](before-sessions.png)](before-sessions.png) | [![Po](sessions.png)](sessions.png) |
| Ustawienia i próbki motywów | [![Przed](before-settings.png)](before-settings.png) | [![Po](settings.png)](settings.png) |
| Zasoby, zarezerwowane miejsca i limity | [![Przed](before-resources.png)](before-resources.png) | [![Po](resources.png)](resources.png) |
| Paleta z operacjami na panelach przed rozmiarami tekstu | [![Przed](before-palette.png)](before-palette.png) | [![Po](palette.png)](palette.png) |
| Historia układów i nazwy profili | [![Przed](before-layouts.png)](before-layouts.png) | [![Po](layouts.png)](layouts.png) |

## Dowody

| Próba | Wynik |
|---|---|
| [D1–D4, makieta i narzędzia](quick.txt) | Desktop, parser, rejestr poleceń, Workspaces i DesktopDpi. 6 testów JS i 9 testów Python. |
| DesktopDpi | Przy 740 × 440 DIP od 1 do 8 ekranów, przewijanie i dostępność kart w skalach 100%, 125%, 150% i 200%. Osobno wskaźnik, Escape, 8 motywów, blokada CPU oraz szerokości 1099, 1100 i 1101 DIP. |
| [Windows Native AOT](summary.json) i [powtórka](repeat.json) | Dwa przebiegi po 8/8 na tym samym pakiecie. |
| [Podziały i dwie instancje okna](workspace.txt) | [Mapa po przywróceniu](bindings.txt) i [druga mapa](repeat-bindings.txt) potwierdzają jedną sesję, dwa ekrany, pięć paneli i cztery różne PID. Dwa panele obserwują ten sam proces na osobnych ekranach. |
| [Zapis i wznowienie](snapshot.txt) | Zachowanie nazwy, historii i aktywacji okna. Po utracie hosta zostaje układ, uruchomienie profilu wymaga osobnej decyzji. |
| [Próba przy ograniczonej dostępności połączeń](pressure.json) | AL_PROBE_CONNECTION_PRESSURE=1. vim-probe 4/4. snapshot-probe **3/4**. [Błąd](pressure.txt) oraz [próba 2](pressure2.txt), [próba 3](pressure3.txt) i [próba 4](pressure4.txt). |
| [WindowRecovery](WindowRecovery.txt) | Zmiana rozmiaru, powrót po luce w ramkach, Ctrl+C i sprzątanie sesji. |

W katalogu głównym uruchom `.\run.ps1`. Sprawdzenie `-BuildOnly` w PowerShell i Git Bash wskazało ten sam `AL.Desktop.exe` z katalogu `artifacts/AVALONIA-UI-209eb1558e9043159eb87e27d494874f/app`. Oba skrypty uruchamiają wersję Windows.

## Co wykryto w trakcie

- Odczyt po rozwinięciu Host capacity wyprzedzał odświeżenie widoku. Próba czeka teraz na widoczny tekst z liczbą miejsc.
- Wyszukanie New screen pasowało także do profili powłok. Osobne wyniki Open profile zachowują wyszukiwanie dawnym hasłem New tab.
- Jedna próba przekroczyła czas oczekiwania na podgląd po ręcznym zapisie. W kodzie zapis automatyczny mógł blokować ręczny. Zapisy ręczne trafiają teraz do wspólnej kolejki, a licznik wstrzymuje kolejne wywołania zegara. Dodano diagnostykę podglądu. Przyczyny pierwotnego przekroczenia czasu nie udało się jednoznacznie potwierdzić.
- Przegląd pierwszej paczki po 8/8 wykazał techniczne identyfikatory profili w historii i zbyt odległe akcje podziału w palecie. Wspólne etykiety są w WorkspaceStyle.ProfileLabel. ToolNavigationProbe sprawdza widoczną nazwę PowerShell.

## Otwarty problem odtwarzania kopii przy limicie połączeń

Pierwszy przebieg przerwał się po 11,954 s w AttachRestoredScreenAsync z komunikatem „The destination window is closing”. Nie dotarł do potwierdzenia zwolnienia miejsc. [Drugi](pressure2.json), [trzeci](pressure3.json) i [czwarty](pressure4.json) przebieg na tej samej paczce potwierdziły oczekiwaną odmowę, zachowanie identyfikatorów pierwotnych okien i możliwość jednoczesnego otwarcia trzech nowych par połączeń. Nie ustalono źródła zamknięcia. Pozostawiono dotychczasowe kryterium testu.

Następna próba w WorkspaceSnapshotProbe.Isolation.cs powinna osobno wymusić zamknięcie celu podczas ConnectAsync oraz odmowę hosta bez zamknięcia okna. Zarejestrować źródło BeginClosing i kolejność zdarzeń względem WorkspaceRestoreCoordinator.ValidateAttempt. W obu wariantach sprawdzić dostępne miejsca, PID i właściciela wejścia po wycofaniu operacji. Do wyjaśnienia problemu G4 pozostaje otwarte.

## Granice i następne kroki

1. Sprawdzić ręcznie fokus, hover, stan wyłączony i komunikaty błędów w jasnym i ciemnym motywie. W szczególności sprawdzić menu wąskich paneli przy 255, 275, 340 i 360 DIP oraz powrót fokusu do terminala. Zrzuty oceniono wizualnie, bez automatycznego porównania pikseli.
2. Ujednolicić zaznaczenia list w katalogu, historii i palecie. W Commands przygotować czytelne nazwy nad identyfikatorami operacji. Po zmianach powtórzyć te same ujęcia.
3. Potwierdzić przenoszenie między monitorami o różnym DPI i pełną obsługę klawiaturą. Próby DPI używają syntetycznych ekranów. Nie obejmują ośmiu jednocześnie działających powłok w każdym motywie ani fizycznych monitorów.
4. Osobno zaprojektować własne nazwy ekranów i kilka pełnych sesji wewnątrz jednego okna. [Otwarte próby G4](../S3/acceptance.md) pozostają osobnym warunkiem wydania.

