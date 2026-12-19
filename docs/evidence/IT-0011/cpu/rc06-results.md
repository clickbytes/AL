# RC06 · rozkład czasu wejścia

18 grudnia 2026 UTC, koordynator. [Hipotezy i metody przed każdą serią](rc06-plan.md). W tle praca dwóch liczników na innych instancjach. A oznacza lab z limitem 500 w Job Object, B oznacza comparison z wyłączonym jedynie limitem CPU. Oddzielne próby po 65 wejść każda.

| Próba | N na wariant | A mediana / p95 / maks. ms | B mediana / p95 / maks. ms |
|---|---:|---|---|
| Odczyt Skia z próbkowaniem czasu CPU, 2 × ABBA | 260 | 23,31 / 28,94 / 912,43 | 23,41 / 27,41 / 30,28 |
| [Obraz WGC](../compositor/rc06-calibration.json), 2 × ABBA | 260 | 34,02 / 42,07 / 349,35 | 34,29 / 40,36 / 50,51 |
| [DispatchTrace i odczyt Skia](trace01.log), 3 × ABBA | 390 | 23,60 / 28,16 / 689,63 | 23,72 / 28,28 / 35,34 |

## Wnioski

Pierwsza seria z [echo.py](../../../../tools/r02/echo.py) dała medianę użycia czasu jednego procesora logicznego przez TerminalFixture równą 77,26% w A oraz 99,55% w B. W oknach między pierwszym wejściem i ostatnią odpowiedzią liczba par bez przyrostu czasu CPU wyniosła w A kolejno 10, 11, 6, 7 i w B zawsze 0. Jednak dla żadnego z trzech wolnych wejść w A nie potwierdzono pełnego przedziału 100 ms bez przyrostu w czasie oczekiwania na gotową ramkę. W [próbie 5](rc06-05-lab/monitor.jsonl) nr 24 i [8](rc06-08-lab/monitor.jsonl) nr 19 w przedziale była tylko jedna próbka. W 8 nr 15 przy dziewięciu próbkach czas CPU rósł nawet podczas oczekiwania. Hipoteza o zatrzymaniu całego procesu nie wyjaśnia tego zdarzenia.

W serii WGC wszystkie znaczniki znaleziono w obu wariantach. Pięć opóźnień ponad 100 ms w A, zero w B. P95 w A do zakończenia zapisu 0,39 ms, do gotowości obrazu w GUI 16,80 ms i do piksela Skia 29,10 ms. W żadnym z 520 pomiarów nie zanotowano oczekujących wejść w chwilach próbkowania.

## Dodatkowe znaczniki procesu

[Osobny fixture](../../../../tests/Integration/DispatchTrace/Program.cs) ma własny skrót w [protokole](../perf/protocol.json) i używa tych samych implementacji obciążenia i generowania pasma kolorów. [Skrypt](../../../../tools/r02/dispatch.py) podstawia go tylko w jednorazowej kopii. To dodatkowe dane diagnostyczne. Nie wliczamy ich do końcowego pomiaru obrazu.

~~~powershell
rtk proxy dotnet publish tests/Integration/DispatchTrace -c Release -r win-x64 --artifacts-path $trace
rtk proxy python -B tools/r02/dispatch.py $stage "$trace/publish/DispatchTrace/release_win-x64/DispatchTrace.exe" $results
~~~

| Przebieg i numer | Odczytano wejście ms | Zakończono wysyłanie ms | Gotowa ramka ms | Piksel ms |
|---|---:|---:|---:|---:|
| [01 A](trace01/01-lab/summary.json) 6 | 340,78 | 340,85 | 351,98 | 359,91 |
| [09 A](trace01/09-lab/summary.json) 0 | 88,35 | 88,47 | 95,14 | 102,76 |
| 09 A 19 | 79,45 | 673,09 | 681,69 | 689,63 |
| [12 A](trace01/12-lab/summary.json) 8 | 466,12 | 466,16 | 478,74 | 483,02 |
| 12 A 61 | 83,83 | 83,89 | 96,38 | 103,43 |

Cztery z pięciu skrajnych opóźnień przypadają głównie przed powrotem z ReadLine. W 12 A nr 8 program rozpoczął sam odczyt dopiero po 466,04 ms, więc opóźnienie powstało już przed wywołaniem. W 09 A nr 19 od odebrania polecenia do zakończenia odpowiedzi minęło 593,64 ms. Mediana tej różnicy w A wynosiła 0,061 ms. Żadnego z tych pomiarów nie można utożsamiać z czasem wykonywania pojedynczego wywołania systemowego. Nie ma śladu przełączeń wątków. Kolejna próba powinna porównać czasy gotowości wątku wejścia i wątku obciążenia przy różnych limitach i tej samej wersji programu. Na podstawie kalibracji nie zmieniamy progu ochrony.
