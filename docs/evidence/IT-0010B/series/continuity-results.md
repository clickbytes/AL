# T5 · 10 minut jednego właściciela na tryb

[Metoda](continuity-plan.md) · [Dane](continuity-b9.jsonl) · [Wynik](continuity-b9.log) · [Publikacje b9](../run-b9/manifest.json)

Po 61 wizyt w odstępach dziesięciosekundowych na wariant, w każdej osobny klient statusu oraz osobny klient pomiaru. Ze statusami początkowymi otrzymano 246 skorelowanych odpowiedzi. Każdy właściciel zachował PID, czas utworzenia i generację do końca swojej serii i wyszedł samodzielnie z kodem 0. Porównujemy mediany w sekundach 60–170 oraz 490–600.

| Tryb | Uchwyty | Commit MiB | Δ prywatnego zestawu roboczego MiB | Δ RSS MiB | Maks. opóźnienie startu wizyty ms |
|---|---|---|---:|---:|---:|
| Managed | 260 → 268 | 10,40 → 11,58 | 0,92 | 2,32 | 4,54 |
| AOT | 142 → 140 | 5,18 → 6,27 | 1,12 | 1,13 | 1,01 |

Nie osiągnięto progów diagnostycznych wzrostu o ponad 16 uchwytów lub 8 MiB commit. W obu trybach mediana pamięci wzrosła. Pojedynczy przebieg bez równoległych kompilacji nie pozwala określić długookresowego trendu. W szczególności nie dowodzi braku wycieków lub zachowania pod obciążeniem PTY.

Odtworzenie `rtk proxy python -B tests/Integration/broker_continuity.py docs/evidence/IT-0010B/run-b9/manifest.json docs/evidence/IT-0010B/series/continuity-b9.jsonl`. Pierwotne założenia określały numer b7. Próba odbyła się na końcowych plikach b9 po recenzjach i dodaniu diagnostyki. Zachowano scenariusz, okna i progi.
