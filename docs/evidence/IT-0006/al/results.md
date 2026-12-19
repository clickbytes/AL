# IT-0006 · AL/01 · pomiar IPC

2026-12-18 · **PASS w zakresie [metody](method.md)**. We wszystkich sześciu przebiegach [prototypu](../../../../spikes/AL.IpcProbe/) potwierdzenia zmiany szerokości nadchodziły, gdy odbiorca danych był zatrzymany. Najdłuższe potwierdzenie w tym stanie zajęło 179,6 µs między procesami i 20,4 µs lokalnie. Otrzymano łącznie 192 MiB zgodnych bajtów. W kolejnej próbie brokera zachować osobny kanał sterowania i jawny limit kolejki.

## Metoda i kontrola poprawności

[Publikacja](attempt-01/00-publish.log) managed Release win-x64, [SDK, źródła i artefakty](attempt-01/09-manifest.log). Próby przeprowadzono w ustalonym z zespołem oknie bez testów obciążeniowych governora. Wariant lokalny wywołuje obsługę JSON w tym samym procesie. W IPC klient uruchamia własny proces i zestawia dwa asynchroniczne named pipes z ograniczeniem CurrentUserOnly. Jeden jest dwukierunkowy dla sterowania, drugi przenosi dane od procesu potomnego do klienta. Klient potwierdza ID i zmianę pola szerokości symulowanej sesji. Zestawienie obejmuje czas od Process.Start do połączenia obu potoków, bez rozgrzewki.

[Źródło](../../../../spikes/AL.IpcProbe/DataSource.cs) cyklicznie powtarza 888 B wyjścia TUI z [pierwszego nagrania](../../IT-0003/al/pty-01.json). [Odbiorca](../../../../spikes/AL.IpcProbe/Receiver.cs) porównuje każdy bajt i numer ramki, następnie liczy SHA-256. [Oddzielny skrypt Python](../../../../spikes/AL.IpcProbe/verify.py) odtworzył skrót z nagrania i przeliczył percentyle z 2160 surowych czasów. [Wynik weryfikacji](attempt-01/07-verify.log) jest zgodny z każdym logiem.

W każdym przebiegu wykonano 394 rundy JSON, w tym 30 rozgrzewkowych, po 120 na trzy fazy pomiaru, dwie kontrole zatrzymania oraz begin i stop. Łączna liczba błędów w sześciu przebiegach wyniosła 0. Zapisany czas rundy obejmuje serializację, obsługę, deserializację i sprawdzenie odpowiedzi. Każda komenda ma limit 2 s. Percentyle to pozycje 60 i 114 po sortowaniu 120 próbek.

## Wyniki

W kolumnach czasu odpowiedzi podano p50 / p95 w µs. Ostatnie kolumny dotyczą danych po wznowieniu odczytu. Przepływność uwzględnia sprawdzanie sekwencji, treści i obliczanie skrótu.

| Log | Spoczynek | Zatrzymanie | Transfer | Start IPC ms | Transfer ms | MiB/s | JSON B |
|---|---:|---:|---:|---:|---:|---:|---:|
| [Lokalnie 1](attempt-01/01-local-1.log) | 4,2 / 6,6 | 4,2 / 6,6 | 4,3 / 9,4 | — | 24,44 | 1309,45 | 31 390 |
| [IPC 1](attempt-01/02-pipe-1.log) | 69,9 / 129,1 | 69,7 / 105,5 | 83,8 / 110,8 | 45,10 | 163,82 | 195,34 | 31 435 |
| [IPC 2](attempt-01/03-pipe-2.log) | 81,6 / 110,7 | 84,9 / 109,6 | 81,7 / 113,0 | 44,37 | 167,95 | 190,54 | 31 433 |
| [Lokalnie 2](attempt-01/04-local-2.log) | 4,3 / 6,7 | 4,2 / 6,7 | 4,3 / 8,9 | — | 23,77 | 1346,31 | 31 370 |
| [Lokalnie 3](attempt-01/05-local-3.log) | 4,3 / 7,8 | 4,5 / 7,1 | 4,3 / 8,8 | — | 24,83 | 1288,76 | 31 380 |
| [IPC 3](attempt-01/06-pipe-3.log) | 68,7 / 92,5 | 83,0 / 106,6 | 82,9 / 123,4 | 44,42 | 165,61 | 193,23 | 31 437 |

Przed pomiarami w pauzie potwierdzono brak postępu przez 58,6–70,1 ms. Kolejka miała 4 elementy, a licznik przyjętych ramek pozostawał na 4 lokalnie i 5 w IPC, gdzie jedna ramka trafia już do potoku. Podczas aktywnego transferu lokalne 120 rund zmieściło się między pierwszą i piątą odebraną ramką. Przy IPC między pierwszą a 115–120. To krótka próbka z początku transferu, bez gwarancji stałego obciążenia przez cały pomiar.

## Granice i błędy

- [Ramki](../../../../spikes/AL.IpcProbe/Frames.cs) mają prefiks długości Int32 little-endian. Maksimum JSON to 512 B przy odczycie. Żądania są szeregowe. W IPC dodatkowe prefiksy 394 par kosztują 3152 B. Dane mają 2048 ramek po 16 KiB plus 4 B numeru i 4 B prefiksu, czyli 16 384 B narzutu IPC. Odczyty dzielono na porcje do 4093 B. Nadmiarową długość 513 B i przedwczesny koniec ramki odrzucono w testach tego samego czytnika na MemoryStream.
- Kolejka przechowuje maksymalnie 4 × 16 388 B = 65 552 B tablic. Poza nią producent może oczekiwać z kolejną ramką, nadawca IPC zapisywać jedną i odbiorca czytać jedną. Test odmowy tworzy dodatkową ramkę próbną. Są to granice pracy w toku. Nie mierzono maksimum pamięci procesu, pozostających do GC alokacji, pamięci runtime ani systemowych buforów potoków. Dla obu potoków po stronie serwera żądano buforów po 4096 B na kierunek.
- Każdy przebieg wymusił odmowę TryWrite na pełnej kolejce i anulował oczekujący WriteAsync bez zwalniania miejsca. Kolejne przyjęte dane dotarły w kolejności bez utraty. Stop nastąpił po opróżnieniu kolejki. Proces roboczy potwierdził stop i wyszedł z kodem 0. Obie strony zwalniają uchwyty. Limit całej próby to 20 s oraz niezależny w każdym procesie wątek kończący go po 30 s. [Po serii](attempt-01/08-workers.log) nie było aktywnych procesów AL.IpcProbe.

| Kryterium | Zakres częściowy i kolejny test |
|---|---|
| IPC-01 | Oddzielne sterowanie i ograniczenie napływu danych działają w tej sesji. Sprawdzić kolejkę wielu klientów, niekooperującą pracę, stop podczas pełnego potoku i zachowanie rezerwacji po deadline. |
| PTY-02 | Bajty nagrania przeszły przez fragmentowany strumień. Powtórzyć na żywym PTY, z dekoderem VT i równoczesnym wejściem klienta. |
| PERF-06 | Pojedyncza sesja i krótki transfer bez regulowania tempa. Potrzebne dłuższe serie 1/5/20 MiB/s, 1/4/16/32 sesje, pomiar pamięci i liczby przestojów. |
| PERF-07 | Zmiana szerokości działa pod obciążeniem. Zmierzyć rzeczywiste sterowanie PTY, serię równolegle wysłanych poleceń, opóźnienie stop i wpływ wielu sesji. |

## Odtworzenie

Z katalogu AL w PowerShell 7. Poniższe polecenia zapisują powtórkę w świeżym katalogu w TEMP. Przed pomiarem wykluczyć równoległe próby obciążenia.

~~~powershell
$art = "$env:TEMP\AL-IPC-$([guid]::NewGuid())"
$inputFile = 'docs/evidence/IT-0003/al/pty-01.json'
rtk proxy dotnet publish spikes/AL.IpcProbe/AL.IpcProbe.csproj -c Release -r win-x64 --self-contained false --artifacts-path $art
$exe = "$art\publish\AL.IpcProbe\release_win-x64\AL.IpcProbe.exe"
$i = 0
foreach ($mode in 'local','pipe','pipe','local','local','pipe') {
    $trial = 1 + [math]::Floor($i / 2)
    $log = "$art\$i-$mode-$trial.log"
    rtk proxy $exe $mode $inputFile $trial > $log
    $code = $LASTEXITCODE
    Add-Content -LiteralPath $log -Value "Exit $code | replay"
    if ($code) { throw "$mode $trial" }
    $i++
}
rtk proxy python spikes/AL.IpcProbe/verify.py $art $inputFile
~~~
