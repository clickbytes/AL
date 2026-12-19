# S6 · kontrola zakresu

Koordynator, 18 grudnia 2026 UTC, po S5 i G1. Na kopii środowiska odpowiadającego [v5](../../IT-0010B/handoff/results.md) użyto istniejącego pliku SoftwareGraph.dll z testów IT-0010B.

```powershell
rtk proxy python -B tools/r02/check_scope.py $sgDll $snapshotV5
```

[Wynik](s6-01.log) zgodny z przewidywaniem. Zmiana wyłącznie Program.cs narzędzia daje STALE, powrót do oryginału przywraca CURRENT. Każde dodanie pliku C# osobno w dziesięciu ścieżkach R02 daje tę samą parę wyników. Odczyt przy STALE nie podaje brief. S10 musi dodatkowo przypiąć tools/r02 i stabilne dowody. Brak indeksu CodeGraph.
