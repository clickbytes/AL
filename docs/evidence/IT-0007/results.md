# IT-0007 — skutki awarii i wiarygodność wyników

2026-12-18 · [Plan](plan.md) · [AL](al/results.md) · [SG05](sg/results.md) · [CG06](cg/results.md)

| Pytanie | Wynik |
|---|---|
| Który proces utrzymuje sesję? | Przy cap 5% i 15% śmierć klienta pozwalała ponownie użyć wejścia. Po awarii właściciela oba uchwyty zasygnalizowały koniec procesów w czasie poniżej 23 ms w trzech próbach. [Powtórka prowadzącego](review-crash.json) 13,8 ms. Bez awaryjnego stopu. |
| Czy test wykrywa nieaktualny PID? | Na żywym uchwycie błędny FILETIME zablokował operację. W pierwszych 50 obserwacjach nie wystąpiło powtórzenie PID. Przyrost danych w IT-0008 umożliwił [dalszą próbę](../IT-0008/pid/plan.md). |
| Kiedy poprzedni dowód wygasa? | Zmieniony wiersz GOV-02, bajt raportu lub biblioteki powoduje STALE. Prowadzący potwierdził 6/6 testów na historycznej DLL. CURRENT dotyczy zgodności badanych wejść. Przesunięcie wiersza bez zmiany treści zachowuje zgodność. Otwarte są zależności, środowisko i pełna polityka awansu zadania. |
| Czy nazwa wskazuje cel wywołania? | Roslyn 8 poprawnych par. Reguła wszystkich dopasowań po nazwie dodaje 5 błędnych par, reguła jednoznacznej nazwy dodaje 1 błędną i pomija 4 właściwe. Surowa ekstrakcja rozpoznaje 25/25 nazw miejsc wywołań w zakresie dodatkowej kontroli. Nie określa to jakości pełnego grafu po rozwiązaniu symboli. |

Prowadzący sprawdził wszystkie osiem par ręcznie i potwierdził błąd lokalizacji Other.Read w pierwotnym wzorcu (wiersz 17 zamiast 16). Wynik oryginalny i ponowne przeliczenie z niezmienionych danych są oddzielne. Powtórzono score.py i audit.py. Wariant C z indeksem pozostaje NOT RUN.

**Dalsza decyzja.** W [IT-0008](../IT-0008/plan.md) powtórzyć publikacje i rozdzielić decyzje dla AL oraz SoftwareGraph. R00 pozostaje otwarte z powodu GOV-03.
