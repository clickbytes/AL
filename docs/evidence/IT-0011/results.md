# IT-0011 · terminal w oknie Avalonia

18 grudnia 2026 UTC. [Plan prac](../../plans/IT-0010B-IT-0011.md) · [Warunek wejścia G1](../IT-0010B/gate.md) · [Uruchomienie](../../../src/AL.Desktop/README.md) · [Decyzje R02](../../adr/R02.md) · [Przeglądy](checkpoints.md)

**Stan prac.** RC06 przeszedł odbiór funkcjonalny. [G2 PASS dla Windows x64](gate.md). [Pomiary](perf/results.md) spełniają cele zbiorcze, skrajne opóźnienia i stabilizacja pamięci pozostają otwarte. Właścicielem jest AL.SessionHost, GUI można zamknąć i otworzyć ponownie w tym samym logowaniu Windows. Nowy klient dołącza do działającej powłoki. Wybierz **Take control**, aby pisać, lub **End session** po przejęciu, aby zakończyć drzewo. Po utracie właściciela nie ma wznowienia starej powłoki.

![Okno RC06 z syntetycznym wejściem, polskimi znakami i kolorami ANSI](desktop/rc06-preview.png)

## Mapa dowodów

| Zakres | Wynik i odtwarzanie |
|---|---|
| K6, T6, P6 | [Kontrakt na starcie](contract.md), [zmiany i granice warstw](../../adr/R02.md), [zależności](../../../src/AL.Desktop/THIRD-PARTY.md), [działający obraz](desktop/rc06-self-test.json). |
| K7, T7, P7, S7 | [Integracja ConPTY](integration/pty.md), [dwie powłoki i rysowanie](desktop/rc06-probe.json), [PowerShell 7, CMD, Windows PowerShell, TUI, Unicode, Ctrl+C i resize](integration/rc06-terminal-01.log), [odmowy](integration/rc06-admission-01.log). |
| K8, T8, P8, S8 | [Właściciel i dwa okna](lifecycle/short.md), [ekran po luce i granica retencji](pty/retention.md), [kontrola epoki w GUI](integration/Desktop-unit06.log), [zdarzenia Avalonia i obraz po luce](integration/window-recovery/README.md), [potwierdzenie koordynatora](review/window-01.log). |
| K9, T9, P9 | [Manifest app](build/rc06/app.json), [wejścia kompilacji](build/rc06/inputs.json), [log publikacji](build/rc06.log), [procesy i role](lifecycle/short.md), [start i wyjście](lifecycle/activation.md), [współbieżne przejęcia](integration/rc06-ownership-01.log), [próby odtworzenia kompilacji](build/reproduction.md), [długie odłączenia](lifecycle/endurance.md), [ponowne użycie miejsc i koszt sprzątania](lifecycle/reap.md). |
| S9 | [Wybór renderera](calibration/idle-results.md), [czas odbioru wejścia](cpu/rc06-results.md), [metoda WGC](compositor/method.md) i [protokół T10/P10](perf/protocol.json). Kalibracja nie wchodzi do wyników końcowych. |
| K10 | [Recenzje i rozwiązanie uwag](review/resolution.md), [Windows Sandbox](sandbox/rc06-full/guest-00.json), [odtworzenie kontroli](review/functional-02.log). Windows gościa raportuje 10.0.19041.0, brak dotnet i współdzielonego runtime. Licznik 3 → 19, jawne zamknięcie i wyjście hosta. |
| T10, P10 | [Wyniki startu, pamięci i 1560 odpowiedzi do obrazu](perf/results.md), [próbki skrajne](perf/blocks.json), [pełna kontrola z paczką](review/final-01.log). |
| S6, S10 | [Zakres v5 na kopii](scope/results.md). [Osobna ocena przekazania](handoff/results.md). NO_INDEX, SG06 otwarte, SG07 wstrzymane. |

## Kontrola przed pomiarami

Koordynator powtórzył [audyt R01](review/preflight-r01.log), [5 testów danych R01](review/preflight-r01-tests.log) i [91 testów SoftwareGraph](review/preflight-sg.log). Testy braku indeksu działały w osobnych katalogach. W AL katalog .codegraph nie istnieje. Nie tworzono indeksu. Zachowano pierwotny START.MD. [Instrukcja odtworzenia](../../../tools/r02/README.md) rozdziela kontrolę danych, ponowne zbudowanie i nowe próby. Sposób przypisania odpowiedzialności przyjęty w [ADR](../../adr/R02.md) obejmuje też pochodzenie parsera i granice zgodności.

## Ręczny powrót, gdy narzędzie sygnalizuje STALE lub MISSING

1. Nie używaj wcześniejszej notatki jako bieżącego planu. Sprawdź listę różnic z handoff, wersję w docs/handoffs/current.json oraz poprzednika. Jeżeli brakuje rekordu, zgłoś przerwę łańcucha.
2. Przeczytaj ten raport, [roadmapę](../../ROADMAP.md) i kryteria PTY-01/02 oraz SESS-01/02 w [START.MD](../../../START.MD). Odróżnij źródła i dowody kandydata od lokalnych zmian. Użyj poniższej kontroli z bieżącymi źródłami. Opcja --archive pomija porównanie źródeł i nie potwierdza ich aktualności.
3. Dla RC06 sprawdź SHA-256 manifestu app równy `32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396`. Wznów pierwszy brakujący test z planu. Po zmianie źródeł zachowaj istniejące próby i utwórz nowego kandydata. Przed przekazaniem ponownie oceń różnice zakresu i poprzednika. Bez tworzenia indeksu ani publikacji zdalnej.

~~~powershell
rtk proxy python -B tools/r02/verify.py
rtk proxy python -B tools/r02/echo_blocks.py
rtk proxy python -B tools/r02/test_verify_sessions.py
~~~

Kontrola danych wymaga Windows x64, Python 3.11+ i psutil. Działa bez uruchamiania okna. [Wynik G1 i ograniczenie pierwotnego T2](../IT-0010B/gate.md) pozostają oddzielne od odbioru terminala.
