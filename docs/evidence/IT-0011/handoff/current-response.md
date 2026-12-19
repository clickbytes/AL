# SG04 · wznowienie bez historii rozmowy

Sol 6.2 low. Świeży agent otrzymał polecenie skorzystania z przypiętego czytnika z jawnym przekazaniem kodu wyjścia, ścieżkę do izolowanej kopii oraz pytania o stan, tożsamość wersji, wynik, ograniczenia i następne kroki. Bez lokalnego katalogu artifacts, bez klucza ani dostępu do rozmowy prowadzącego. Odpowiedź poniżej z dostosowanymi odnośnikami.

> Przypięty czytnik zakończył się kodem **0**. Stan odczytu, wybór wersji i stan wejść to `CURRENT`. Brief jest dostępny, lista różnic pusta. Pełna wersja to `2d8574d298ef7aec46d1e10de41e5718c110acff44eccb171e847b4d8b0ecd01`. `CURRENT` potwierdza zgodność wejść odczytu. [docs/handoffs](../../../handoffs)
>
> **IT-0011 / AL R02 odebrano z G1 i G2 PASS w zakresie Windows x64.** Kandydat AL.Desktop RC06 to terminal Avalonia z ConPTY. SHA-256 manifestu dostawy `docs/evidence/IT-0011/build/rc06/app.json` to `32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396`.
>
> W tej samej sesji logowania, na tym samym koncie i w tym samym katalogu, właściciel utrzymuje powłokę po zamknięciu lub awarii okna. Wybór sesji i **Take control** przywracają sterowanie. **End session** kończy drzewo. Po godzinie i zmianie wersji dopuszczonego klienta ten sam licznik wzrósł o **11 811**. Sprawdziłem źródła i zapisane dowody poleceniem `rtk proxy python -B tools/r02/verify.py`, które zwróciło **0**, w tym PASS dla awarii, aktualizacji i pomiarów. [docs/evidence/IT-0011/results.md](../results.md)
>
> Utrata właściciela, wylogowanie lub restart kończą możliwość powrotu. Zakres obejmuje zaufany katalog, lokalną niepodpisaną paczkę z osadzoną ścieżką PDB i limity dwóch procesów, 384 MiB commit i 5% CPU. Stabilizacja pamięci RC06 i skrajne opóźnienia pozostają otwarte. Echo WGC osiągnęło p95 42,72 ms i maksimum 625,01 ms. [gate.md](../gate.md) · [perf/results.md](../perf/results.md)
>
> W AL oceń gotowość IT-0012 dla R03, ALC-01 i lokalnego REG-01. Uzgodnij kontrakt zmiany rozmiaru fontu, podgląd, wykonanie i odczyt UI. Usuń deklarację w kopii i wskaż odwołania do aktualizacji. W SoftwareGraph SG06 pozostaje otwarte, SG07 wstrzymane, a decyzja o indeksie AL należy do użytkownika (`NO_INDEX`). [docs/ROADMAP.md](../../../ROADMAP.md)

Ocena koordynatora [według klucza sprzed próby](current-key.md) wynosi 5/5. W kolejności kryteriów potwierdzono poprawny stan i wersję czytnika, odbiór oraz skrót właściwego pliku app.json, działanie i granice wznowienia, otwarte problemy i sposób ich sprawdzenia, a także następny krok AL i osobny status SG. [Powtórzenie prowadzącego](stage-replay.log) daje zgodne wyniki. Jedna próba nie wystarcza do uogólnienia jakości wznowienia na kolejne iteracje.
