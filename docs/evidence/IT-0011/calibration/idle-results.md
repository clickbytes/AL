# S9 · wybór renderera

18 grudnia 2026 UTC. Koordynator, [hipotezy i kolejne decyzje](idle-plan.md). Ta sama stacja, zmiana konfiguracji w kopiach źródeł. [Metoda WGC](../compositor/method.md) i narzędzia idle.py oraz compositor.py. Podczas części kalibracji trwały odłączone liczniki. Liczby dotyczą wstępnych porównań. Każda pełna próba echa obejmuje 65 znaczników i własny spis skrótów programów w images.json.

| Wariant | P95 WGC chroniony, ms | P95 bez limitu CPU, ms |
|---|---:|---:|
| q11 domyślny | [45,95](../compositor/q11-accel-wgc/summary.json) | [42,95](../compositor/q11-accel-base/summary.json) |
| q11 programowy | [59,30](../compositor/q11-soft-wgc/summary.json) | [brak 64](../compositor/q11-soft-base.log) |
| D q12 bez zwłoki | [57,81](../compositor/q12-bundle/summary.json) | [50,47](../compositor/q12-comparison/summary.json) |
| E q13 drugi sygnał | [brak 64](../compositor/q13-bundle.log) | [brak 64](../compositor/q13-comparison.log) |
| F q14 wątek UI | [69,85](../compositor/q14-bundle/summary.json) | [75,07](../compositor/q14-comparison/summary.json) |
| G q15 RedirectionSurface | [56,48](../compositor/q15-bundle/replay.json) | [50,56](../compositor/q15-comparison/summary.json) |
| H q16 programowy D bez odmalowania starej klatki | [57,11](../compositor/q16-bundle/summary.json) | [55,25](../compositor/q16-comparison/summary.json) |
| I q17 programowy C bez odmalowania starej klatki | [82,24](../compositor/q17-bundle/replay.json) | [56,53](../compositor/q17-comparison/summary.json) |

[Domyślna konfiguracja](q11-accel-idle/summary.json) osiągnęła 102,96 MiB mediany prywatnej pamięci i 104,90 MiB p95. Mediana GPU wyniosła 34,52 MiB dedykowanej i 3,08 MiB współdzielonej. [Programowa](q11-soft-idle/summary.json) zeszła do 23,00 MiB i 24,64 MiB, ale nie wystawiła instancji licznika GPU. To nie dowodzi zerowego kosztu kompozytora.

Wybór domyślnej akceleracji i grupowania C. Ograniczyć zbędne wybudzenia bezczynnej sesji przez wydłużenie oczekiwania na sygnał ze 100 do 1000 ms, z powiadomieniem przy zmianie praw i odłączeniu. Zapytania nadal weryfikują prawa po obudzeniu. Zostawić pominięcie odmalowania identycznej klatki przy wejściu bez przewijania ani zaznaczenia. Przewidywanie przed pomiarem RC04 to spadek mediany pamięci okna poniżej 100 MiB, zachowane p95 WGC i [budzenie czytelników przy przejęciu](../integration/SessionHost-unit03.log). Sprawdzić również możliwy koszt wyścigu przy przejęciu bezczynnej sesji.
