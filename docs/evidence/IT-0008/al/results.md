# IT-0008 — powtórzenie prób R00 z samych źródeł

2026-12-18 · Windows 10.0.19044 x64, 16 procesorów logicznych, PowerShell 7.6.6, .NET SDK 10.0.403. [Plan](../plan.md). **R00 pozostaje otwarte.**

## Kontrola danych bez obciążenia

Z katalogu AL wykonać `rtk proxy python -B tools/r00/audit.py`. Kod 0 potwierdza, że dane zawierają opisany wynik łącznie z niezaliczonym GOV-03. Skrypt porównuje aktualne źródła trzech prototypów z drugą kompilacją, przelicza średnie CPU i testuje spójność zapisanej próbki, sekwencji zdarzeń i odpowiedzi. Nie uruchamia nowych procesów testowych Windows poza interpreterami skryptów weryfikujących logi.

## Dwie pełne serie

| Obserwacja | [Przed dodatkowym scenariuszem](attempt-01/summary.json) | [Po rozszerzeniu klienta i potomka](attempt-02/summary.json) |
|---|---:|---:|
| [AOT i managed 1](attempt-01/aot.log) oraz [2](attempt-02/aot.log) | 12 + 12 | 12 + 12 |
| PTY, poprawne i odrzucone przypisanie | PASS | PASS |
| Sesja pod 5% i 15% CPU | 2/2 | 2/2 |
| Awaria właściciela | 3/3 | 3/3 |
| Mediana przy 5% CPU | 4,657% | 4,744% |
| Mediana przy 15% CPU | 14,083% | 14,408% |
| Różnica median | 9,426 pp | 9,663 pp |
| [IPC 1](attempt-01/ipc/verify.log) oraz [2](attempt-02/ipc/verify.log) | 192 MiB, 6/6 | 192 MiB, 6/6 |
| [Szczyt 1](attempt-01/memory-detail.json) i [2](attempt-02/memory-detail.json) | FAIL | FAIL |

[Manifest 1](attempt-01/manifest.json) i [manifest 2](attempt-02/manifest.json) obejmują wersje źródeł oraz skróty opublikowanych plików. Powtórzenie użyło nowych katalogów źródeł i wyników, osobnego czystego checkoutu ModuleApps z IT-0001, tych samych instalacji SDK, narzędzi systemowych i lokalnych pamięci podręcznych pakietów. W logach publikacji zastąpiono prywatną ścieżkę bazową przez %TEMP%. Nie było czystej instalacji systemu. [Kontrola AOT-01](../aot-offline/results.md) pozostaje do wykonania na drugim obrazie.

Weryfikator powstał po przeglądzie pierwszego krótkiego przebiegu bez pomiarów CPU. Dodano oddzielne sprawdzenie błędu 1455, przekroczenia przy odmowie i aktualnej tożsamości, dopasowanie SHA-256 strumienia TUI do IT-0003 oraz trzykrotne odtworzenie awarii. [Testy walidacji](../../../../tools/r00/test_validation.py) sprawdzają także brak danych i odmienny błąd. W końcowej serii oba procesy po awarii zakończyły się w ciągu 24 ms. Potwierdzenia przy zatrzymanym odbiorcy IPC miały p95 116,9–131,4 µs. Wejście IPC to powielone bajty TUI ze świeżej próby PTY. Nie mierzono czasu od naciśnięcia klawisza do renderowania.

## Nowa seria z obciążeniem

Wymaga wydzielonego okna bez innych obciążeń, 16 procesorów logicznych, co najmniej 2 GiB dostępnej pamięci fizycznej, PowerShell 7 oraz narzędzi Native AOT. Użyć czystego checkoutu wskazanego w [IT-0001](../../IT-0001/results.md). Katalog wyników musi być nowy.

~~~powershell
$contracts = 'C:\path\to\ModuleApps'
$log = "$env:TEMP/AL-R00-check-$([guid]::NewGuid())"
rtk proxy python -B tools/r00/replay.py $contracts $log --cpu
~~~

Bez flagi --cpu pomijana jest seria sześciu długich pomiarów. Pozostałe próby nadal obejmują pracę syntetyczną i test limitu pamięci. Skrypt kończy się kodem 1 przy odtworzonym FAIL pamięci i zapisuje summary.json. Awaria samej procedury również może dać kod 1. Sprawdzić obecność podsumowania i przyczynę w logu. [Seria łączona](../combined/results.md) oraz [ponowienie alokacji](../retry/results.md) mają osobne procedury.

## Integralność archiwum

Po zakończeniu recenzji zapisano [listę SHA-256](archive.sha256) dla 76 plików obu serii oraz prób łączonych, ponowienia alokacji, wariantów limitu i odtworzenia PID. Oprócz tego audit.py sprawdza listy źródeł i wejść dla testu PID oraz sesji łączonej. Lista pozwala wykryć przypadkową zmianę danych od chwili jej zapisania. Nie jest podpisem i nie potwierdza pochodzenia plików. Nie obejmuje wszystkich dokumentów i prób VT ani pełnych zależności maszyny.

Sprawdzono `rtk proxy python -B -m unittest discover -s tools/r00 -p "test_*.py"`. Wszystkie 11 przypadków przeszło, w tym podmiana FAIL na PASS w kopii, brak pliku, powtórzenie pozycji, wyjście poza katalog i pusta lista. Testy nie zmieniają zapisanych dowodów.
