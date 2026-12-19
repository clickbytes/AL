# IPC w działającej sesji ConPTY

**Wybrać oddzielny kanał sterowania i danych do kolejnej próby.** Przy nasyconej kolejce kontrolowany TUI odczytał rzeczywisty rozmiar okna i odpowiedział na klawisz. W dwóch pełnych porównaniach odebrano wszystkie 3456 mierzonych potwierdzeń resize, po 32 na sesję. Każdy stop potwierdził tożsamość TUI, kod 79 oraz pustą grupę. Pomiar dotyczy syntetycznej treści i rzeczywistych zmian okna, bez renderera.

## Chronologia i wyniki

Pierwsze 9/9 zgodnie z [metodą](method.md), 288 mierzonych zmian, 6 × 32 MiB zgodne z wzorcem. [Odtworzenie](../../IT-0008C/review/live.log). [Pierwsza próba porównania](failure-01.md) przerwana w dziewiątej sesji po przekroczeniu czasu. [Druga](failure-02.md) wykazała odczyt 103×25 zamiast 104×25. Poprawiono obserwację rozmiaru okna w obu programach i sprawdzanie przesunięcia w buforze wariantu sygnałowego. Pierwszych niepełnych serii nie włączono do agregatów. Nie ma pewności, czy obie przerwała ta sama przyczyna.

Poniższe wartości to mediana p95 potwierdzeń w 9 uruchomieniach i mediana czasu CPU właściciela, w ms. W każdym wierszu po lewej wartość przy odpytywaniu, po prawej przy powiadomieniach. [Kryterium](optimization.md) to oszczędność co najmniej 5 ms i koszt CPU do 130% bazowego + 15,625 ms. Druga seria obejmuje dodatkowo [łączenie zapisów](packed-plan.md).

| Seria | Tryb | p95 resize | CPU właściciela | Ocena |
|---|---|---:|---:|---|
| [pair-03](pair-03.log) | odczyt | 32,19 → 16,47 | 484,375 → 312,500 | PASS |
| pair-03 | pauza i wznowienie | 32,08 → 16,34 | 406,250 → 546,875 | FAIL CPU o 3,125 |
| pair-03 | przerwanie | 32,11 → 16,44 | 296,875 → 218,750 | PASS |
| [packed-01](packed-01.log) | odczyt | 32,19 → 16,11 | 500,000 → 421,875 | PASS |
| packed-01 | pauza i wznowienie | 32,07 → 16,14 | 421,875 → 546,875 | PASS |
| packed-01 | przerwanie | 32,13 → 16,13 | 234,375 → 109,375 | PASS |

Mediana CPU przy wznowieniu w obu wariantach sygnałowych jest identyczna. Różnica w werdykcie wynika ze zmiany wyniku bazowego. Koszt właściciela obejmuje pełny proces i podlega kwantyzacji. Do przyjęcia łączenia zapisów na stałe potrzeba bezpośredniego porównania wariantów sygnałowych.

Maksima odpowiednio dla pair-03 i packed-01 wyniosły 47,38 i 41,18 ms dla resize z rozgrzewkami, 11,51 i 8,17 ms dla stop oraz 36,41 i 22,05 ms na wyjście właściciela i zamknięcie rur po odpowiedzi. Każda seria obejmuje 2160 wymian sterujących i 36 × 32 MiB odebranych danych ze zweryfikowanym SHA-256. Przy przerwaniu właściciel przyjął pięć ramek, cztery czekały w kolejce, żadna nie miała potwierdzenia zakończenia zapisu. To 64 KiB ładunku w kolejce i 16 KiB w zapisie. Liczba bajtów przekazanych częściowo do bufora jądra pozostaje nieznana. Producent może dodatkowo oczekiwać z kolejną ramką. Przyjęcie do kolejki nie oznacza odbioru.

[Próba PID](../pid/live.md) wykazała cztery naturalne powtórzenia w pair-03. Skala wielu kanałów ma [odrębny plan](../../IT-0008C/stream/plan.md).

## Odtworzenie

Z katalogu AL, na tym samym SDK .NET 10 i Windows x64. Polecenie offline weryfikuje skróty zarejestrowanych źródeł, warianty, dane i zgodność podsumowań. Opcjonalne `--restore-live <nowy-katalog>` zapisuje źródła pierwszej wersji z [różnic](live-01/sources.json) i niezmienionych wejść. Potwierdzono ponowną kompilację tej wersji, bez wymagania bitowej zgodności publikacji w innej ścieżce. Dla przerwanych par 01 i 02 zachowano wyniki częściowe i diagnostykę bez pełnego archiwum kodu pośredniego.

```powershell
rtk proxy python -B spikes/AL.LiveIpcProbe/replay.py
$art = Join-Path $env:TEMP ("AL-live-" + [guid]::NewGuid())
foreach ($kind in "poll","signal","packed") {
    $project = if ($kind -eq "packed") { "AL.PackedIpcProbe" } else { "AL.LiveIpcProbe" }
    $poll = $kind -eq "poll"
    rtk proxy dotnet publish "spikes/$project" -c Release --no-self-contained "-p:UsePolling=$poll" --artifacts-path "$art/$kind"
    if ($LASTEXITCODE) { throw "publish $kind" }
}
$base = "$art/poll/publish/AL.LiveIpcProbe/release_win-x64/AL.LiveIpcProbe.exe"
$signal = "$art/signal/publish/AL.LiveIpcProbe/release_win-x64/AL.LiveIpcProbe.exe"
$packed = "$art/packed/publish/AL.PackedIpcProbe/release_win-x64/AL.PackedIpcProbe.exe"
foreach ($exe in $signal,$packed) {
    rtk proxy $exe check
    if ($LASTEXITCODE) { throw "check" }
    $out = Join-Path $art ([guid]::NewGuid().ToString())
    rtk proxy python -B spikes/AL.LiveIpcProbe/compare.py $out --poll $base --signal $exe
    if ($LASTEXITCODE) { throw "review $out" }
}
```

Wynik procesu 0 oznacza ukończone porównanie. Ocenę optymalizacji pokazują osobne pola latency i cpu. W obu porównaniach etykieta signal wskazuje sposób oczekiwania. Skład publikacji rozróżniają pliki inputs.json i skrót DLL.
