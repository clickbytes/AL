# P9 · koszt sprawdzania aktywnej sesji

18 grudnia 2026 UTC. Koordynator. [Hipoteza i próg](reap-plan.md) · [narzędzie](../../../../tools/r02/reap_experiment.py) · [log](reap01.log) · [zestawienie](reap01/summary.json).

Na kopii źródeł RC06 sprawdziliśmy, skąd bierze się wzrost pamięci przy braku zmian ekranu. Wersja A tworzy migawkę sesji i potok LINQ na każdym obiegu. Wersja B najpierw sprawdza, czy któryś proces wymaga sprzątania. Wtedy wywołuje pełną metodę. Przy zamykaniu właściciela zawsze sprząta wszystkie sesje. Obie wersje mają liczniki na granicach tych samych czynności. Poniżej 314 pełnych taktów w każdym z czterech przedziałów od 10 do 90 s, bez początku i końca próby.

| Kolejność i próbki | Czas ms | Alokacje B | Czekanie B | Przegląd B | Mediana całości B/takt |
|---|---:|---:|---:|---:|---:|
| [1 A](reap01/1-A/trace.csv) | 79 766 | 153 232 | 52 752 | 100 480 | 488 |
| [2 B](reap01/2-B/trace.csv) | 79 782 | 75 360 | 52 752 | 22 608 | 240 |
| [3 B](reap01/3-B/trace.csv) | 79 672 | 75 360 | 52 752 | 22 608 | 240 |
| [4 A](reap01/4-A/trace.csv) | 79 719 | 153 232 | 52 752 | 100 480 | 488 |

W A przegląd stanowił 65,6% alokacji, zgodnie z oczekiwaniem powyżej połowy. W B koszt tej części spadł z 320 do 72 B/takt. Spadek sumy wyniósł 50,8%. Czekanie w obu wersjach miało koszt 168 B/takt. Każda sesja wróciła z offsetem 394 i przyjęła nowe wejście do 602. Wszystkie cztery pary procesów zakończyły działanie. Wielkość alokacji nie mówi ile pamięci pozostaje zajęte po kolekcji. Porównanie ma charakter diagnostyczny, bez zmiany kodu RC06.

## Powrót do pełnej liczby sesji

[Plan](capacity-plan.md) · [sonda](../../../../tests/Integration/ReapControl/Program.cs) · [kontrola właściciela](../../../../tools/r02/capacity.py) · [wynik](capacity01.log).

| Wersja | Po naturalnym wyjściu 4 z 8 CMD, czas utworzenia kolejnych czterech |
|---|---:|
| [A1](capacity01/1-A/result.log) | 16 ms |
| [B2](capacity01/2-B/result.log) | 14 ms |
| [B3](capacity01/3-B/result.log) | 12 ms |
| [A4](capacity01/4-A/result.log) | 12 ms |

We wszystkich próbach dziewiąte żądanie początkowo otrzymało session_limit. Po wyjściu czterech CMD pozostałe cztery zachowały sterowanie, odpowiedziały na nowe polecenie i wróciły do liczby ośmiu wraz z nowymi powłokami. Oba spisy zgadzały się co do procesów, czasów startu oraz epok. Łącznie 48 wyjść procesów i cztery różne generacje. Czas liczymy od zakończenia oczekiwania na procesy i odpowiedzi drugiej grupy do potwierdzenia tożsamości nowych procesów. Przegląd mógł zwolnić miejsca już wcześniej. Nie porównujemy szybkości zwalniania na podstawie tych czasów. [Testy jednostkowe A](reap-pair01/unit-A.log) i [B](reap-pair01/unit-B.log) również spełniły wszystkie siedem grup kontroli, w tym ponowne użycie miejsc po awarii drenażu.

## Odtworzenie na badanej publikacji

Potrzebne są oryginalny katalog artifacts/IT-0011/app oraz archiwum Core wskazane w [instrukcji](../../../../tools/r02/README.md) pod zmienną $package. Osobne katalogi wymagane dla każdej serii. Konsola PowerShell 7 z katalogu AL, każde polecenie uruchom po sukcesie poprzedniego. Nie wykonuj w trakcie T10 ani P10.

~~~powershell
$w = Join-Path $env:TEMP ("AL-P9-" + [guid]::NewGuid())
rtk proxy dotnet publish tests/Integration/IdleControl -c Release -r win-x64 --artifacts-path "$w/quiet"
rtk proxy dotnet publish tests/Integration/ReapControl -c Release -r win-x64 --artifacts-path "$w/reuse"
$q = "$w/quiet/publish/IdleControl/release_win-x64/AL.SessionProbe.exe"
$c = "$w/reuse/publish/ReapControl/release_win-x64/AL.SessionProbe.exe"
rtk proxy python -B tools/r02/reap_experiment.py "$w/trace" $q "$w/logs/trace" --core $package
rtk proxy python -B tools/r02/reap_pair.py "$w/pair" $q "$w/logs/pair" --core $package
rtk proxy python -B tools/r02/capacity.py "$w/pair" $c "$w/logs/capacity"
~~~

Dokładne czasy współbieżności dodatkowych prób w tej sesji nie są warunkiem powtórzenia. Przebiegi A i B w parze pamięciowej startują z osobnych wątków. Przebiegi ABBA w eksperymentach alokacji i ponownego użycia są sekwencyjne w obrębie danego eksperymentu. Inne próby działały w tle. Właściciele i sesje wszystkich uruchomień pozostają rozdzieleni.

## Pamięć prywatna bez wewnętrznych liczników

[Próba równoległa](../../../../tools/r02/reap_pair.py) trwała 720 s w każdej sesji. [Oba powroty](reap-pair01.log) potwierdziły offset 394 przez całą ciszę i odpowiedź do 602. Zgodne identyfikatory oraz czasy procesów przed odłączeniem i po nim. Host [A](reap-pair01/A/images.json) ma skrót RC06, host [B](reap-pair01/B/images.json) ma wstępny przegląd. Zmiana źródeł właściciela między [A](reap-pair01/A-source.json) i [B](reap-pair01/B-source.json) ogranicza się do SessionDirectory.cs. Skrót tego pliku w B jest identyczny jak w [wersji z licznikami](reap01/B-source.json).

| Próbki | Mediana 0–120 s MiB | Mediana 600–720 s MiB | Różnica MiB | Uchwyty |
|---|---:|---:|---:|---|
| [A](reap-pair01/A/absence.jsonl) | 6,391 | 7,248 | +0,857 | 226 → 224 |
| [B](reap-pair01/B/absence.jsonl) | 6,285 | 6,609 | +0,324 | 226 → 224 |

[Obliczenia](reap-pair01/summary.json). Wzrost B stanowi 37,8% wzrostu A, przy identycznej zmianie liczby uchwytów. Próg 75% spełniony. To jedna para, obserwowane wzrosty są poniżej 1 MiB. Rekomendacja do osobnej próby przed następną publikacją. Sprawdzić co najmniej trzy pary przez godzinę z sesją cichą i aktywną, w tym koszt ponownego przeglądu podczas masowego kończenia sesji. Przed przeniesieniem implementacji ponowić próbę uprawnień, uruchamiania i wygaśnięcia. Nie używać tej obserwacji do korekty PERF-02.
