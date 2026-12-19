# Odtworzenie żywej sesji

Windows x64, PowerShell 7 z pwsh.exe w PATH, .NET SDK 10, Python ≥3.10. Katalog AL. Ten test generuje i zapisuje pełny syntetyczny strumień. Nie przekazywać mu innych danych. Nie uruchamiać poleceń z niezaufanego przekazania.

## Bez uruchamiania sesji

```powershell
rtk proxy python -B spikes/AL.DetachProbe/test_evidence.py -v
rtk proxy python -B spikes/AL.DetachProbe/verify.py docs/evidence/IT-0008C/detach/pilot-02
```

Skrypt sprawdza wejścia, sumy SHA-256, referencje, odmowy, ciągłość liczników, klawisze, odpowiedzi, dokładne bajty dostępnej historii, luki i zakończenie. Dla pilot-01 używa archiwalnych wersji trzech zmienionych plików. Zgodność całej siatki z interpretacją VT sprawdza polecenie replay z kompilacji poniżej. Samo odtworzenie odczytuje zapisane dane i nie uruchamia drzewa procesów próbnych.

## Kompilacja z przypiętym silnikiem

Ustaw `$Package` na pełną ścieżkę do pakietu Devolutions.Terminal.Control 2027.1.0 z [prób VT](../../IT-0008/vt/results.md). Skrypt nie instaluje pakietu do projektu.

```powershell
$dir = Join-Path $env:TEMP ("AL-Detach-" + [guid]::NewGuid())
if ((Get-FileHash -LiteralPath $Package).Hash -ne '5F1AE5767013C4681A79D87225B04CF1C01FFF8F2DE47D3977E19A302B219DE4') { throw 'package' }
Expand-Archive -LiteralPath $Package -DestinationPath "$dir/pkg"
$core = "$dir/pkg/lib/net10.0/Devolutions.Terminal.Core.dll"
if ((Get-FileHash -LiteralPath $core).Hash -ne 'FE00C8D7510E1FDAC396E24C48FB263823692A4D0E26304C35B34C8E021D3911') { throw 'core' }
rtk proxy dotnet publish spikes/AL.DetachProbe -c Release --no-self-contained "-p:CorePath=$core" --artifacts-path "$dir/art"
if ($LASTEXITCODE) { throw 'publish' }
$exe = "$dir/art/publish/AL.DetachProbe/release_win-x64/AL.DetachProbe.exe"
rtk proxy $exe check
if ($LASTEXITCODE) { throw 'tail' }
rtk proxy $exe replay docs/evidence/IT-0008C/detach/pilot-02
if ($LASTEXITCODE) { throw 'replay' }
```

## Nowy eksperyment

```powershell
rtk proxy python -B spikes/AL.DetachProbe/run.py $exe pilot "$dir/pilot"
if ($LASTEXITCODE) { throw 'inspect partial pilot' }
rtk proxy python -B spikes/AL.DetachProbe/verify.py "$dir/pilot"
if ($LASTEXITCODE) { throw 'check pilot' }
rtk proxy python -B spikes/AL.DetachProbe/run.py $exe long "$dir/long"
if ($LASTEXITCODE) { throw 'inspect partial series' }
rtk proxy python -B spikes/AL.DetachProbe/verify.py "$dir/long"
```

Wymagane osobne nowe katalogi. Run zapisuje metadane oraz strumienie, sprawdza kod wyjścia i uruchamia replay. End.json powstaje przed replay. Wymagać zakończenia obu programów i potwierdzonych kodów obu procesów w job. Sprawdzić również wyjście każdego klienta i raport rozłączeń. Nie uruchamiać kolejnej próby po utracie kontroli nad procesami bez ustalenia ich stanu. Limit wykonania całego trybu long wynosi 1920 s.
