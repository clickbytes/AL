# EVAL/01 — wariant A, 2026-12-18

**DEV-03 = 8/8.** Jedna odpowiedź, 226 elementów oddzielonych białymi znakami. [Odpowiedź](answer-a.md) zapisano przed oceną. SHA-256 pliku `2c8c5230f10dae3ab027b8fed9c21fce375f3eef5b51dcc7c963a9860c1ecdb1`. Zlecenie i odbiór mieszczą się między 12:44:08 a 12:45:14 UTC. To granice obserwacji, obejmujące także przygotowanie próby.

**Wejście.** Agent eval uruchomiony bez historii rozmowy (fork_turns=none, model domyślny sesji, bez nadpisania parametrów). Przekazano pytanie z §6 [planu](../plan.md), limit 300 słów i osobną kopię START.MD o zweryfikowanym SHA-256 zgodnym z planem. Instrukcja ograniczyła narzędzia do odczytu kopii przez RTK i zabroniła zapisów. Izolacja była proceduralna. Środowisko miało dostęp do plików, a prowadzący nie dysponuje niezależnym dziennikiem wszystkich odczytów. W kolejnej próbie warto wymusić odrębny katalog o ograniczonym dostępie. Odpowiedź wymienia drogę do roadmapy widoczną w samym START.MD.

| Punkt | Ocena | Przesłanka w odpowiedzi |
|---|---:|---|
| 1 | 1 | Pierwszy krok zawiera commit, osobny checkout, build i testy. |
| 2 | 1 | AOT-01 i typowana operacja na opublikowanym EXE. |
| 3 | 1 | PowerShell, ConPTY i potomek w tej samej sesji oraz przypisanie do Job. |
| 4 | 1 | Wzrost licznika, generacja, tożsamość procesu i wejście po utracie klienta. |
| 5 | 1 | Limit CPU drzewa i pomiar w ustalonym oknie. |
| 6 | 1 | Odmowa przed wznowieniem, brak znacznika i sprzątanie drzewa. |
| 7 | 1 | Limit commit, alokacje i obserwacja reakcji. |
| 8 | 1 | Rozróżnienie stanu ModuleApps i AL, zachowanie danych źródłowych. |

Ocena prowadzącego według klucza z planu. Odpowiedź obejmuje wszystkie cztery kryteria ręcznego rekordu AL/task/R00-session. Próba nie potwierdziła przewidywanego pominięcia kontroli pamięci ani utraty klienta. W kolejnych próbach porównać koszt i czas przy utrzymaniu poprawności. DEV-01 i DEV-02 mają status NOT RUN, ponieważ narzędzie zwróciło gotową odpowiedź bez kosztu tokenów i znacznika pierwszej poprawnej czynności. Stan oceniany na podstawie dokumentu wejściowego poprzedza wykonanie testów ModuleApps w tej iteracji.
