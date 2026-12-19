# S9 · kalibracja odbioru obrazu

18 grudnia 2026 UTC, koordynator, [metoda i hipotezy](plan.md). Wszystkie próby używają tego samego programu testowego w dwóch parach pakietów, własnego okna bez aktywacji i czterech wywołań po 65 zmian. W trakcie pojedyncza odłączona sesja pair1 wykonywała licznik. P95 to najbliższa ranga. Odczyt piksela Skia sprawdza własną powierzchnię okna. Nie mierzy odświeżenia fizycznego monitora.

| Wariant | Próby | Mediana ms | P95 ms | Maks. ms | Zgodne piksele | Narysowane klatki |
|---|---|---:|---:|---:|---:|---:|
| A, odczyt co 30 ms | [A1](a07-echo-01.json), [A2](a07-echo-02.json) | 36,424 | 56,838 | 492,627 | 130 | 131 |
| B, oczekiwanie po stronie hosta | [B1](b08-echo-01.json), [B2](b08-echo-02.json) | 23,005 | 29,537 | 242,343 | 130 | 259 |

Mediana spadła o 13,419 ms. [Wersja A](a07.txt) i [wersja B](b08.txt) korzystają z identycznego TerminalFixture. W obu grupach brak pominiętych zmian zgłoszonych do renderowania i oczekujących wejść w chwilach próbkowania. Dwie operacje rysowania w B zwykle odpowiadają najpierw lokalnemu echo konsoli, następnie odpowiedzi programu.

## Koszt procesora

[Drugie porównanie](../cpu/results.md) rozstrzyga o grupowaniu odpowiedzi. Samo obniżenie p95 nie daje gwarancji dla każdego klawisza.

## Start

[Próba nowego procesu](q08-cold-process/summary.json) i [próba z istniejącym właścicielem](q08-warm/summary.json) po dwa starty potwierdziły dostępność danych trzech liczników GPU w 4/4 przypadkach. Rejestrujemy prywatny commit, RSS i pamięć GPU jako odrębne pomiary. Kontrola GPU działa według [metody](gpu.md). Nie sumować współdzielonego GPU z RSS.
