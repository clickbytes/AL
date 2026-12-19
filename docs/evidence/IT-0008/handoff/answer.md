**R00 pozostaje otwarte.** Pakiet IT-0008 ma status `CURRENT`, bez różnic względem manifestu. Weryfikacja trzech historycznych pomiarów zakończyła się kodem 0 i odtworzyła wyniki.

| Próba | CPU | SESS | GOV-03 | Szczyt grupy w B |
|---|---:|---|---|---:|
| 01 | 4,383% | PASS | FAIL | 405 991 424 |
| 02 | 4,785% | PASS | FAIL | 406 118 400 |
| 03 | 4,757% | PASS | FAIL | 406 171 648 |

**Blokada GOV-03.** We wszystkich próbach szczyt grupy przekroczył limit 402 653 184 B mimo odmowy alokacji. Przyrost sumy `PrivateUsage` wyniósł zero. CPU pozostało poniżej 5%.

**Następny test.** Po zapisaniu hipotezy, granic i procedury sprzątania porównać identyczne stany po odmowie alokacji 8 MiB, w jednym z nich próbując mniejszej alokacji bez zwalniania bloków. Pozwoli to rozróżnić zapis szczytowy i faktycznie dostępny commit. Zachować pierwotne kryterium GOV-03.

**Granice wniosku.** Wyniki dotyczą Windows x64, 16 procesorów logicznych, PowerShella i kontrolowanego potomka. Zachowanie dowolnego programu przy odmowie pozostaje nieznane. AOT-01 na czystym Windows oraz dodatni odczyt indeksu CodeGraph pozostają `NOT RUN`. Nie uruchamiałem nowych pomiarów.
