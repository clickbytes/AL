# K10 · sprawdzenie uwag recenzji

18 grudnia 2026 UTC. Koordynator po [przeglądzie transportu](transport.md), [przeglądzie cyklu życia](k10.md) i [ocenie pomiaru](measurement.md). Recenzenci badali tekst i zapisane dane, nie kontrolowali samodzielnie wszystkich przebiegów. Rozdzielamy poprawki i próby wykonawcze.

| Ryzyko | Zmiana | Dowód i granica |
|---|---|---|
| Zablokowane wejście | Koniec przekazany ConPTY pozostaje synchroniczny. Lokalny zapis ma asynchroniczny potok i budżet 3 s. Utrata danych lub procesu klienta anuluje operację. Nie powtarzamy automatycznie wejścia. | [Test potoku](../pty/input.md) oraz [test niezależnych sesji](../integration/SessionHost-unit02.log). Jeżeli jedynie tor komend zostanie zamknięty w trakcie zapisu, EOF może być zauważone po zakończeniu bieżącego zapisu. Nie ma gwarancji wycofania już przekazanych bajtów. |
| Utrata kanału danych | Kontrola czeka na powiązanie, zamknięcie dowolnego kanału kończy rejestrację. | [RC03 channels](../integration/rc03-channels-01.log) utrzymuje proces klienta i kontrolę przy zamykaniu samych danych. Obserwator potwierdza jednorazowe zwolnienie prawa i przejmuje sesję. |
| Wyjście w chwili łączenia | OwnerLifetime szereguje decyzję o wyjściu z przyjmowaniem klientów i uwzględnia połączenia krótsze od taktu sprzątania. Klient powtarza jedynie etap łączenia. | [Zegar testowy](../integration/SessionHost-unit02.log) oraz ponowienie uruchomień przez terminal. Gdy klient nadal widzi właściciela, błąd transportu nie autoryzuje uruchomienia drugiego właściciela. |
| Awaria drenażu | Odbiornik budzi oczekujących także w finally. Utrata wyjścia przy działającym procesie oznacza awarię. Oddzielny reaper zwalnia zasoby. Init uwzględnia brak wątku drenażu. | [Test kontrolowanego wyjątku adaptera](../integration/SessionHost-unit02.log) obejmuje zgłoszenie przy odczycie, sprzątanie bez odczytu, wyjątek w Dispose i ponowne użycie ośmiu miejsc. Rzeczywistej awarii planisty wątku nie wymuszano. |
| Starszy właściciel v1 | Po jawnej odmowie follow okno przechodzi na read, z przerwą 30 ms między kolejnymi odczytami. Tylko odczyt. | [Powrót RC03 do q07](../lifecycle/rc03-from-q07/result.json) przy niezmienionym hoście z wcześniejszej próby. Ścieżka dotyczy wejścia wersji zgodnej do zaufanego zestawu. |
| Nieaktualny tryb VT | AttachmentState wiąże prawo wejścia z epoką ramki. Odmawia cofnięcia epoki, sesji oraz offsetu. Take wymaga migawki. Resize zostaje związany z ID i epoką. | [Test kontrolera](../integration/Desktop-unit01.log) i [dwa procesy GUI](../lifecycle/rc03-pair/result.json). Pierwszy przeszedł do roli obserwatora i odebrał późniejszą klatkę. |
| Sprzężenie warstw | ITerminalProvider oraz ITerminalSession izolują reguły sterowania od Win32. ImagePins weryfikuje skróty, PeerAuthenticator procesy, HostLauncher uruchamia właściciela. | [Testy właściciela](../../../../tests/Unit/AL.SessionHost.Tests/Program.cs) korzystają z kontrolowanego adaptera bez działających powłok. [Rzeczywisty terminal](../integration/rc03-terminal-01.log) sprawdza te same granice. |
| Tożsamość prób i gotowość wejścia | Odrębne PromptTick i ReadyTick, obecność CanWrite, dokładny skład drzewa, walidacja czasów i liczników. WGC koduje pełny numer próbki, potwierdza PID i identyfikator instancji. Testowany program sprawdza efektywny limit CPU. | [Chroniony](../compositor/trial-03/summary.json) i [porównawczy](../compositor/trial-04/summary.json). Wyniki końcowe wymagają całej serii i zgodnej wersji. |

Ponowna ocena po zamrożeniu artefaktów ma powtórzyć testy z tej samej publikacji. Kalibracja i krótkie testy nie stanowią jeszcze decyzji G2.

## Powtórzenie po uwagach o pełnej serii

Drugi przegląd wskazał, że same podsumowania nie dowodzą kolejności prób ani zgodności każdego EXE. [Próba generalna](../calibration/windows-01/summary.json) objęła obie fazy z weryfikacją inwentarzy, procesu, zegara monotonicznego i UTC. [Testy zmian na kopii](../../../../tools/r02/test_replay.py) potwierdziły wynik bazowy i odrzucenie dziewięciu uszkodzeń, w tym brakującego znacznika 64, nakładania się prób, zmiany limitu i innego czasu startu właściciela. [Wynik testów](metrics-01.log). Kontrola wykrywa niespójności zapisu. Nie jest niezależnym podpisem źródła danych.

Osobna recenzja wymagań wskazała trzy kwestie. [Pochodzenie parsera](../../../adr/R02.md) potwierdza AL-R00-1. Druga i trzecia dotyczą przejścia przez procedury zdarzeń Avalonia oraz narysowania stanu po rzeczywistej luce w odbiorze. Wcześniejsze próby potwierdzają synchronizację w dwóch klientach protokołu, testy kontrolera oraz przejęcie w dwóch GUI. Dodatkowa próba z testowym wejściem okna musi pozostawać odróżniona od prób dostarczonego RC06.

## Zamknięcie próby okna

Sol wykonał [cztery przebiegi](../integration/window-recovery/README.md) z testowym wejściem. Przejściowy timeout dotyczył złej nazwy znacznika w teście. Fixture wypisuje TICK 2. Koordynator przejrzał obsługę zdarzeń, porównanie pól i czas życia sondy, po czym [ponowił kompilację i próbę](window-01.log). Wszystkie 31 [wejść przed zmianą](window-01/desktop-inputs.json) zgodne z RC06. [Kopia po zmianie](window-01/test-inputs.json) różni się dodaniem sondy oraz rejestracją jej w Program.cs. [Laboratorium](window-01/lab.json) ma nowy Desktop i session.images. Ten sam host i TerminalFixture.

Koordynator potwierdził zmianę 87×25 → 67×20, Unicode, zatrzymanie odbioru od 1482 do 263659, komunikat o luce, zgodność 20 fragmentów obrazu, kursora i trybów ze stanem właściciela, powrót do bufora głównego, świeżą odpowiedź i powrót do PowerShell po Ctrl+C w trakcie działania licznika. Zdarzenia kierowane bezpośrednio do kontrolki. Brak sprzętowego testu klawiatury, IME lub systemowego schowka. Równość flag przy tym stanie nie sprawdza działania każdego możliwego trybu klawiatury.

## Kontrola liczb po P10

Drugi recenzent Sol po zakończeniu rejestracji przeliczył wyniki z plików w perf i sandbox bez importowania modułów projektu. Użył najbliższej rangi i ponownie dobrał klatki po oznaczeniach. Poniżej zestawienie prowadzącego na podstawie odpowiedzi recenzenta oraz porównania z [wynikiem narzędzia](final-summary.log).

| Kontrola | Niezależne przeliczenie | Zgodność |
|---|---|---|
| p95 stacja i gość, ms | 313,5341 / 277,4687 i 373,6679 / 239,3404 | 4/4 |
| Maksima MiB, prywatna okna, RSS okna, prywatna czterech procesów | 98,0898 / 76,1484 / 110,3984 | 3/3 |
| A · p95 i maksimum ms | 42,7217 / 625,0058, przebieg 5 i indeks 15 | 780/780 dopasowań, 19 powyżej 50 ms, 10 powyżej 100 ms |
| B · p95 i maksimum ms | 40,0200 / 50,3310, przebieg 19 i indeks 39 | 780/780 dopasowań, 1 powyżej 50 ms i 0 powyżej 100 ms |

Recenzent potwierdził także dwa p95 pojedynczych procesów A powyżej 50 ms oraz brak takich procesów B. Kontrola dotyczy doboru klatek i obliczeń na zapisanych danych. Nie jest niezależnym powtórzeniem akwizycji ani diagnozą przyczyny. Koordynator sprawdził oba [przebiegi](../perf/rc06-12-lab/summary.json) [powyżej celu](../perf/rc06-21-lab/summary.json) i [wynik całej kontroli z paczką](final-01.log).

Końcowa regresja · [9 testów kontrolnych](regression-final.log) z polecenia `rtk proxy python -B -m unittest discover -s tools/r02 -p "test_*.py" -v` przeszło. Potwierdzono [odczyt po wyłączeniu porównania z bieżącym kodem](archived-final.log) oraz osobno [pełne porównanie źródeł i plików w artifacts](final-01.log). Katalog app zawiera 18 zgodnych plików, razem 39,51 MiB. Oba manifesty app.json mają SHA-256 `32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396`. Odtworzenie danych nie uruchamia ponownie T10/P10.
