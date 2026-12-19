# S9 · grupowanie zmian i koszt CPU

Koordynator, 18 grudnia 2026 UTC. [Hipotezy](../calibration/plan.md). Powtórzenie z pomiarem CPU metodą różnicy czasu procesu w pierwszej i ostatniej próbce z przedziału 65 oznaczonych wejść. Próbki co około 100 ms. Wynik CPU w procentach jednego procesora logicznego, dane w podkatalogach zgodnych z nazwami prób. Metoda daje szacunek. Nie ma gwarancji idealnie równych okien czasowych. Wszystkie próby obejmują 65 zgodnych pikseli i kończą się kodem 0.

```powershell
rtk proxy python -B tools/r02/echo.py $bundle $result
```

| Próba | Odbiór | P95 piksela ms | Maks. ms | Klatki | CPU GUI % | CPU obciążenia % |
|---|---|---:|---:|---:|---:|---:|
| [A1](a1.log) | timer | 52,93 | 54,33 | 65 | 7,36 | 69,82 |
| [B1](b1.log) | sygnał | 31,18 | 35,98 | 130 | 13,16 | 69,71 |
| [B2](b2.log) | sygnał | 30,81 | 695,38 | 130 | 8,04 | 66,58 |
| [A2](a2.log) | timer | 52,98 | 55,89 | 65 | 5,69 | 76,38 |
| [B3](b3.log) | sygnał | 27,64 | 69,76 | 129 | 10,50 | 79,45 |
| [C1](c1.log) | grupowanie u właściciela | 27,77 | 389,86 | 67 | 6,45 | 75,70 |
| [C2](c2.log) | grupowanie u właściciela | 29,30 | 542,85 | 66 | 8,13 | 79,80 |
| [B4](b4.log) | sygnał | 36,69 | 372,88 | 127 | 8,29 | 70,46 |
| [U1](u1.log) | B bez limitu CPU | 29,81 | 50,48 | 130 | 10,49 | 99,57 |
| [U2](u2.log) | B bez limitu CPU | 28,02 | 30,57 | 130 | 9,08 | 99,13 |

Wybór C. Dwa pomiary p95 poniżej 30 ms, 133 klatki wobec 256 w B3 i B4 oraz niższy koszt CPU okna. Właściciel po sygnale i przed ponownym sprawdzeniem członkostwa czeka 4 ms na grupowanie kolejnych zmian. Czas rzeczywisty zależy od planisty. Odczyt nowego stanu od −1 nie ma tej zwłoki. Oczekiwanie na zmianę ma limit 100 ms, po którym klient odświeża także stan sterowania. Polecenia nie czekają na tę operację.

Wysokie wartości maksymalne występują w kilku wariantach z limitem. W [B2](b2/monitor.jsonl) czas CPU programu nie zmienił się przez sześć kolejnych próbek w trakcie opóźnienia. Dwie dodatkowe próby U nie wykazały tak długich przerw. To nie identyfikuje jednoznacznej przyczyny. Próby U dotyczą B, więc P10 wymaga jeszcze osobnego porównania na wybranym C. Nie zmieniono limitu wersji użytkowej.
