# Transport i opóźnienie zatrzymania

**24/24 punktów przeszły** [kryteria](plan.md). Windows x64, praca równoległa z innymi próbami. [Surowe wejścia](matrix-01/inputs.json), [wyniki każdego punktu](matrix-summary.json). W 24 przebiegach po 90 s sprawdzono 18 720 MiB i 8640 zapytań statusowych. Każdy punkt miał prawidłowe sumy, kolejność i zakończenie. Tempo 1, 5 lub 20 MiB/s dotyczy całej grupy 1, 4, 16 lub 32 logicznych kanałów.

| Miara | Lokalnie | Named pipe |
|---|---:|---:|
| Najmniejsze tempo względem celu | 99,985% | 99,915% |
| 32 kanały, cel 20 MiB/s | 19,998 | 19,985 |
| Najwyższe p95 sterowania w punkcie, ms | 0,0070 | 0,2773 |
| Najwyższe p95 podczas pauzy, ms | 0,0073 | 0,3222 |
| Najdłuższe zapytanie, ms | 0,343 | 2,103 |
| Minimalny przyrost u pozostałych podczas pauzy, ramki przy N > 1 | 96 | 93 |
| Najdłuższa blokada producenta, ms | 2004,0 | 2004,4 |
| Najdłuższy stop, ms | 109,52 | 112,11 |
| Suma czasu CPU procesów z 12 punktów, s | 3,92 | 13,84 |

Zatrzymanie pierwszego odbiorcy na dwie sekundy ograniczyło producenta przez kolejkę o głębokości czterech ramek. Sterowanie i pozostali odbiorcy robili postępy. To wynik dla odseparowanego sterowania syntetycznego. [Rzeczywisty resize](../../IT-0008B/ipc/results.md) badano oddzielnie. Macierz nie obejmuje kosztu 32 procesów PTY, renderowania ani pamięci GUI. Jeden przebieg na punkt nie mierzy zmienności pomiędzy powtórzeniami.

## Dodatkowe badanie stop

[Hipoteza oczekiwania](stop-plan.md), [rozkład czasów](stop-detail.md), [warunki decyzji](warm-plan.md), [wynik](warm-summary.json). Próba B zamyka jedną pustą kolejkę przed uruchomieniem producentów. W każdym wariancie po pięć przebiegów, 32 kanały przy łącznych 5 MiB/s, 30 s. Wszystkie 20 spełniło kryteria poprawności i p95 sterowania. Mediany w ms.

| Wariant | Stop | Stop ≥75 ms | Setup + start + stop + finalizacja | Czas łącznie¹ | CPU | Najdłuższe TryComplete w sesji |
|---|---:|---:|---:|---:|---:|---:|
| Local A | 108,63 | 4/5 | 115,98 | 30123,46 | 234,38 | 110,14 |
| Local B | 1,82 | 0/5 | 12,58 | 30018,57 | 234,38 | 0,10 |
| Pipe A | 9,17 | 2/5 | 215,59 | 30197,83 | 1203,13 | 3,32 |
| Pipe B | 6,79 | 0/5 | 153,11 | 30143,97 | 984,38 | 0,17 |

¹ Suma zarejestrowanych faz. DataMs zawiera start. Pomiar nie obejmuje całego wywołania z zewnątrz.

Wariant B spełnił ustalone progi lokalnie. Dla pipe spadek mediany stop wyniósł 2,38 ms przy wymaganych 25 ms. Pozostawiamy oryginalną ścieżkę macierzy. Wrócić do optymalizacji lokalnej przy wielu równocześnie kończonych kanałach w docelowym runtime. Próba nie ustala przyczyny w CLR. Nie pomijamy oczekiwania na pracujące zadania.

## Powtórzenie z katalogu AL

```powershell
rtk proxy python -B spikes/AL.StreamProbe/verify.py docs/evidence/IT-0008C/stream/matrix-01
rtk proxy python -B spikes/AL.StreamProfile/summary.py docs/evidence/IT-0008C/stream/warm-01
# Nowe katalogi wyników i kompilacji
$work = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
rtk proxy dotnet publish spikes/AL.StreamProbe -c Release --artifacts-path "$work/build" -o "$work/app"
rtk proxy python -B spikes/AL.StreamProbe/run.py "$work/app/AL.StreamProbe.exe" "$work/matrix" matrix
rtk proxy python -B spikes/AL.StreamProfile/warm.py "$work/pairs"
```
