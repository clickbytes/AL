# G2 · odbiór IT-0011

18 grudnia 2026 UTC. Koordynator, po [G1](../IT-0010B/gate.md) i [kontrolach K10](review/resolution.md). Zakres [R02 oraz PTY-01/02, SESS-01/02](../../../START.MD) w [planie wspólnym](../../plans/IT-0010B-IT-0011.md). Lokalny Windows x64, kandydat RC06.

**G2 PASS dla R02 na badanym Windows x64.** 21:35 UTC. Można rozpocząć przegląd gotowości IT-0012. Decyzja dotyczy lokalnej wersji z żywym właścicielem sesji. Zastrzeżenia dotyczące skrajnych opóźnień i pamięci obowiązują nadal. [Raport](results.md) · [Instrukcja uruchomienia](../../../src/AL.Desktop/README.md) · [Odtworzenie](../../../tools/r02/README.md)

## Co sprawdzono

| Kryterium | Ocena i zakres |
|---|---|
| Desktop Native AOT | PASS. [18 plików app](build/rc06/app.json), [wejścia kompilacji](build/rc06/inputs.json), [powłoki z kopii](desktop/portable-probe.json), [gość bez .NET](sandbox/rc06-full/guest-00.json). Osobne EXE właściciela i klienta, Avalonia i Skia, bez WebView i modelu AI. |
| PTY-01 | PASS. [PowerShell, PowerShell 7, CMD, osobne PTY, Unicode, TUI, resize i Ctrl+C](integration/rc06-terminal-01.log). [Zdarzenia kontrolki i odpowiedzi](review/window-01.log) powtórzone na osobnym testowym Desktop AOT. [Odmowa przy braku backendu](integration/rc06-admission-01.log). |
| PTY-02 | PASS dla kontrolowanych strumieni. [64 MiB i fragmentacja](pty/retention.md), [ConPTY i przełączanie bufora](integration/pty.md). Przyrost do 65 536 bajtów lub 1024 wpisów, historia główna do 100 wierszy. Gap z bieżącą migawką poza granicą. Pełnej historii po przekroczeniu retencji nie odzyskamy. |
| SESS-01 | PASS. [Zamknięcie, awaria, zgodna zmiana wersji i utrata właściciela](lifecycle/short.md), [godzina odłączenia przy zmianie klienta](lifecycle/endurance.md), [wygaśnięcie](lifecycle/activation.md). Licznik +11 811 w RC06, ten sam proces i czas startu, nowa odpowiedź, potwierdzone zakończenie drzewa. Dodatkowe 90 min po awarii GUI dotyczy RC02. |
| SESS-02 | PASS. [8 wyścigów o prawo zapisu](integration/rc06-ownership-01.log), [dwa okna](lifecycle/rc06-pair/result.json), [utrata kanału](integration/rc06-channels-01.log), [porównanie narysowanego stanu z migawką drugiego klienta](integration/window-recovery/README.md). Stare uprawnienia odrzucone. |
| Zamknięcie | Zamknięcie GUI, jego awaria lub Detach pozostawiają aktywną sesję. End session po potwierdzeniu przez kontrolera kończy drzewo. Po utracie właściciela nowy start daje pustą generację. Brak trwałego przywrócenia procesów po wylogowaniu lub restarcie Windows. |
| Środowisko i zaufanie | Jedna instalacja, to samo konto i logowanie, chroniony katalog. [Granice procesu](../../adr/R02.md). Osiem sesji, dwanaście par kanałów, do dwóch procesów w grupie powłoki, 384 MiB commit i 5% CPU. Rozbudowane łańcuchy poleceń mogą przekroczyć limity. |

## Ograniczenia i decyzje dalsze

- [Stabilizacja pamięci RC06](lifecycle/endurance.md) pozostaje otwarta. Zmiana ostatnich median kwadransowych +1,88 MiB przy kryterium do 1 MiB. [Wstępny przegląd sesji](lifecycle/reap.md) zmniejszył alokacje w oddzielnym eksperymencie. Sprawdzić w długich parach przed włączeniem do aplikacji.
- Publikacja lokalna jest niepodpisana i zawiera ścieżkę do PDB. [Dwie identyczne publikacje diagnostyczne](build/reproduction.md) pokazują, jak ją wyeliminować w kolejnej wersji. Nie podmieniono plików pomiarowych. Osobno wymagają sprawdzenia IME, schowek, szczególne przypadki szerokich znaków i fizyczne wejście.
- [G1](../IT-0010B/gate.md) zachowuje opis ograniczenia T2. Test kontrolowanej pauzy odbiornika nie potwierdza wielu fal niepełnych transmisji. Broker R01 i właściciel sesji R02 mają odrębne protokoły. Nie przenosimy automatycznie wyników wydajności i ochrony pomiędzy procesami.
- SG04 oceniamy osobno. Brak indeksu CodeGraph pozostawia SG06 otwarte, SG07 wstrzymane. Bez zmian zewnętrznego ENTAGLE.

## Pomiary i odtworzenie

[Raport T10 i P10](perf/results.md) · [surowa chronologia startów](perf/T10.jsonl) · [przebiegi WGC](perf/P10.jsonl) · [agregaty](perf/summary.json) · [sprawdzenie na paczce](review/final-01.log).

| Cel | Wynik |
|---|---|
| PERF-02 · do 100 MiB prywatnych okna | Maksimum 98,09 MiB przy 81 próbkach. Wszystkie cztery procesy razem do 110,40 MiB. GPU osobno, 9/9 odczytów. |
| PERF-04 · do 500 ms | Stacja, po 20 startów, p95 cold-process 313,53 ms, warm 277,47 ms. W 20 świeżych profilach gościa p95 odpowiednio 373,67 i 239,34 ms. Cache systemowy pozostawiono. |
| PERF-05 · p95 do 50 ms | 780 wejść na wariant. Do obrazu WGC p95 42,72 ms w wersji z limitem i 40,02 ms bez limitu CPU. Dwa z 12 procesów chronionych przekroczyły cel we własnym p95. W grupie chronionej 10 odpowiedzi powyżej 100 ms i maksimum 625,01 ms. Potrzebna dalsza optymalizacja przy zachowanej ochronie. |

Obie fazy zachowały kolejność i okna pomiarów. Cele optymalizacji spełniono przy zakresie i agregacji z planu. Wynik nie gwarantuje granicznego czasu reakcji na każde naciśnięcie klawisza. Weryfikacja obejmuje wejście programowe i kompozytor Windows.
