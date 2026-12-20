# M5 · koszt migracji

**Decyzja robocza** · porównanie wymaga stabilnego A/A. Nie włączamy wydania na podstawie samej regresji funkcjonalnej. [Stan wyjściowy](../M0/results.md) · [Próby pilotażowe, łącznie z nieudanymi](../M0/attempts.json) · [Progi](../../../../plans/MODULEAPPS-SESSIONS.md#proponowane-kryteria-decyzji).

| Publikacja Release win-x64 | A | B | Różnica |
|---|---:|---:|---:|
| Cały katalog app, bajty | 51 230 970 | 51 570 938 | +339 968, czyli +0,66% |
| dotnet publish SessionHost, s | 9,2 | 13,2 | +4,0 |
| dotnet publish Desktop, s | 44,7 | 38,3 | −6,4 |

Czas dotyczy jednej kompilacji danego programu z logu publikatora, bez wnioskowania o przyspieszeniu. Rozmiar uwzględnia wszystkie pliki katalogu aplikacji. Obie publikacje pochodzą z identycznego zestawu wersji zależności.

## Odtworzenie

Przygotuj publikacje A i B z `--tests`, włączając audyt wejść i weryfikację każdej wersji przez jej własne narzędzia. Zbuduj również obie wersje managed Release z osobnymi katalogami `--artifacts-path`. Procedura zakłada PowerShell 7 z Windows x64, Python z psutil i interaktywny pulpit. Zmienne `$stageA`, `$stageB`, `$buildA` i `$buildB` wskazują odpowiednio dwa etapy publikacji i dwa katalogi artefaktów managed. `$scratchA` to oddzielna kopia źródeł A przeznaczona wyłącznie do kompilacji wspólnego klienta po zbudowaniu A. Nie używaj tej kopii do późniejszej weryfikacji oryginalnego wydania.

~~~powershell
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ("AL-comparison-" + [guid]::NewGuid())
New-Item $root -ItemType Directory | Out-Null
$project = "tests/Integration/Sessions/AL.SessionProbe"
Copy-Item "$project/*.cs" "$scratchA/$project" -Force
rtk proxy dotnet publish "$scratchA/$project" -c Release -r win-x64 -p:PublishAot=true -p:IlcTreatWarningsAsErrors=true -o "$root/probe" --artifacts-path "$root/compile"
if ($LASTEXITCODE) { throw "Probe publish failed" }
$probe = "$root/probe/AL.SessionProbe.exe"
$tools = "tools/r02/Measurements"
foreach ($item in @(@($stageA, 'a', $buildA), @($stageB, 'b', $buildB))) {
    $stage, $arm, $build = $item
    rtk proxy python -B "$tools/prepare_moduleapps.py" $stage $stageA $probe "$root/lab-$arm"
    if ($LASTEXITCODE) { throw "AOT fixture failed" }
    rtk proxy python -B "$tools/prepare_moduleapps.py" $stage $stageA $probe "$root/managed-$arm" --managed $build
    if ($LASTEXITCODE) { throw "Managed fixture failed" }
}
rtk proxy python -B -u "$tools/compare_sessions.py" "$stageA/app" "$stageB/app" "$root/lab-a" "$root/lab-b" "$root/managed-a" "$root/managed-b" "$root/series" --max-cpu 40 --wait 3600
~~~

[Macierz](../../../../../tools/r02/Measurements/compare_sessions.py) uruchamia próby pojedynczo, oddzielnie dla AOT i managed. `--pilot` skraca serię i nie kwalifikuje wydania. `--suites rpc memory` wybiera zakres. `--max-cpu` i `--wait` kontrolują jedynie rozpoczęcie serii po pomiarze obciążenia maszyny przez trzy sekundy. Ten filtr dodano po przeciążonym pilocie. Nie usuwa pomiarów po starcie, nie zmienia budżetów. Kody wyjścia to 0 dla sukcesu, 1 dla błędu próby lub braku warunków do startu, 2 dla wyniku niejednoznacznego oraz 3 przy stwierdzonej regresji.

[Program zbierający](../../../../../tools/r02/Measurements/moduleapps.py) używa świeżej instancji na każdy przebieg. `app` w AOT używa nienaruszonych katalogów produktu. Pozostałe próby korzystają z prywatnych kopii z identycznym klientem, fixture i przypiętymi obrazami. Managed mierzy hosta i Desktop w Release, klient zewnętrzny pozostaje natywny. [Presja 16 procesów](../../../../../tools/r02/Measurements/pressure.py) mierzy koszt startu i listy łącznie, sprawdza jednego właściciela, jego wyjście i mierzy CPU hosta bez terminala przez dwie sekundy. Puste odczyty nie badają długości wewnętrznej kolejki.

Do przeliczenia pliku użyj `rtk proxy python -B tools/r02/Measurements/moduleapps.py analyze <plik.jsonl.gz>`. Dla pressure użyj funkcji `pressure.analyze(meta, rows)` z nagłówkiem w pierwszej linii i listą pozostałych rekordów. Czasy p95 RPC są obliczane ze wszystkich próbek operacji, bootstrap losuje całe pary niezależnych procesów. Przepustowość PTY używa faktycznej długości danych zaokrąglonej w dół do wielokrotności wiersza 80 B. Wynik dotyczy dostarczenia do klienta. Potwierdzenia renderowania okna i czasy startu są mierzone osobno.

## Ograniczenia

W pierwszym pilocie RPC A/A przy obciążeniu maszyny sięgającym 100% dwa z sześciu przebiegów zwróciły rpc_exit. Nie ustalono jednoznacznej przyczyny. Zapisano również nieudane próby pamięci. Wyniki tej serii nie wchodzą do porównania A/B. Zmiana licznika i logowania wymaga ponownego zbadania obu stron.

Pomiar nie izoluje czasu renderowania ostatniej linii dużego wydruku w GUI ani czasu listowania katalogu przez PowerShell. Dwa okna i blokada konsumenta mają oddzielne próby poprawności. Wewnętrzne liczniki strat i odbudów nie są dostępne przez IPC. Nie należy z tych prób wnioskować o czasie odpowiedzi działającej równolegle niezależnej sesji ani o czasie renderowania polecenia ls.
