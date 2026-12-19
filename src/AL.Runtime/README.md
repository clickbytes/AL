# AL.Runtime dla Windows x64

Pierwszy niezależny host dwóch modułów, w trybie jednorazowym lub przez lokalny broker. Moduły liczą komórki siatki i potwierdzają doręczenie zdarzenia. W tym wydaniu nie uruchamiają powłoki. [Żywy PTY](../../docs/evidence/IT-0008C/detach/results.md) działa w osobnej próbie.

## Budowanie

Z katalogu AL, PowerShell 7, .NET SDK 10, Python 3.11+ x64, RTK i obsługa Native AOT w narzędziach Visual Studio C++ z Windows SDK. Do kompilacji potrzebny jest projekt Abstractions z [ModuleApps 0.3.0](https://github.com/ppotepa/ModuleApps/tree/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e). Użyj gotowego checkoutu tej rewizji albo przygotuj oddzielną kopię.

~~~powershell
$modules = Join-Path $env:TEMP "ModuleApps-$([guid]::NewGuid())"
rtk proxy git clone --no-checkout https://github.com/ppotepa/ModuleApps.git $modules
if ($LASTEXITCODE) { throw 'clone' }
rtk proxy git -C $modules checkout --detach 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e
if ($LASTEXITCODE) { throw 'checkout' }
rtk proxy pwsh -NoProfile -File tools/r01/verify.ps1 -ModuleAppsRoot $modules
if ($LASTEXITCODE) { throw 'runtime checks' }
~~~

[Skrypt](../../tools/r01/verify.ps1) wypisuje nowy katalog TEMP oraz obie ścieżki EXE. Sprawdza rewizję i lokalne zmiany w Abstractions, buduje testy i publikacje, odpytuje obie wersje i sprawdza przerwanie. Opcja `-Full` dodaje testy pełnej kolejki, odbiornika i terminów obsługi, kontrolę praw na obu publikacjach, wyścigi startowe i ponad 160 s pomiarów bezczynności. Opcja `-Sandbox` dodatkowo uruchamia izolowany obraz Windows Sandbox z wyłączoną siecią i zapisuje wynik w osobnym katalogu. Wymaga dostępnej funkcji Windows Sandbox. W tej próbie skrypt nie uruchomi drugiej sesji obok działającej.

Do szybkiego uruchomienia samej wersji managed z już przygotowanym checkoutem wystarczy poniższa kompilacja.

~~~powershell
$art = Join-Path $env:TEMP "AL-managed-$([guid]::NewGuid())"
rtk proxy dotnet build src/AL.Runtime -c Release "-p:ModuleAppsRoot=$modules" --artifacts-path $art
if ($LASTEXITCODE) { throw 'build' }
$exe = Join-Path $art 'bin/AL.Runtime/release/AL.Runtime.exe'
rtk proxy $exe status
rtk proxy $exe diagnose ipc
'{"columns":80,"rows":24}' | rtk proxy $exe measure
~~~

## Sprawdzenie instalacji

Polecenie `diagnose ipc` tworzy krótkotrwałą sesję diagnostyczną w obrębie uruchomionego obrazu. Każda próba ma prywatną parę potoków i weryfikację, że obie strony należą do bieżącego procesu. Nie przyjmuje dodatkowych argumentów ani wejścia. Wynik poprawny ma kod 0 i trzy wpisy `invalid_json`, `frame_size`, `unknown_peer`. Sprawdź równość wartości `before` i `afterDenial` oraz kolejno 1, 2 i 3 w `afterControl`. Testuje odmowy i powrót wewnątrz jednego EXE. Dostęp dwóch procesów, wybór właściciela oraz jego bezczynność mają oddzielne kontrole w verify.ps1.

## Dwa wywołania w tej samej generacji

~~~powershell
$id = [guid]::NewGuid().ToString()
$owner = rtk proxy $exe broker $id status | ConvertFrom-Json
if ($LASTEXITCODE) { throw 'owner' }
'{"columns":80,"rows":24}' | rtk proxy $exe broker $id measure --generation $owner.generation
if ($LASTEXITCODE) { throw 'measurement' }
~~~

Uruchom blok razem. Po około trzech sekundach bezczynności właściciel kończy pracę. Wskazanie generacji zapobiega automatycznemu uruchomieniu zamiennika. Bez niej pierwsza komenda może utworzyć nowy proces. Wynik zawiera ID instancji, PID właściciela, generację, ID żądania i obiekt result. Dla przykładu cells i displayed mają wartość 1920. Do eksperymentu z dłuższym czasem życia służy wywołanie `serve ID --idle-ms 80000` w oddzielnej konsoli przed pierwszym klientem. Zakres 1000–120000 ms.

## Rozpoznawanie wyniku

| Wynik | Znaczenie dla klienta |
|---|---|
| `owner_unavailable` | Próba połączenia nie powiodła się, a przy kontroli brak znacznika właściciela. |
| `owner_busy` | Przy sprawdzeniu istniał znacznik, lecz połączenie nie doszło do skutku. Nie wiadomo, czy proces już nasłuchuje ani czy zakończył pracę chwilę później. |
| `owner_unverified` | Nie udało się sprawdzić znacznika. Klient nie uruchamia nowego właściciela. |
| `unknown_peer` | Nie udało się potwierdzić tożsamości drugiej strony. |
| `stale_generation` | Odpowiedź lub żądanie dotyczy innej generacji. |
| `access_denied` | Właściciel nie dopuścił do rozpoczęcia operacji z tym uprawnieniem. |
| `not_admitted` | Wyczerpany limit przyjętych operacji. |
| `timeout` lub `connection_lost` | Po wysłaniu żądania efekt może być nieznany. Nie powtarzaj automatycznie operacji. |

## Opcjonalny nadzór właściciela

Proces rodzica może uruchomić `serve ID --idle-ms 8000 --policy-stdin` z wydzielonym potokiem stdin i stale odbieranym stdout. Nigdy nie podłączaj tu treści PTY, niezaufanego pliku ani poleceń klienta. Pierwszy wiersz odpowiedzi ma format `GENERATION none`. Przypnij tę generację we wszystkich klientach. Nadzorca wysyła po jednym wierszu ASCII zakończonym LF lub CRLF i czeka na potwierdzenie `GENERATION MODE` przed kolejnym. Obsługiwane maski to `none`, `status`, `measure` i `both`. Zmiana maski unieważnia oczekujące zlecenia z wcześniejszej wersji. Praca już rozpoczęta może się zakończyć.

Niepoprawny wiersz lub EOF zamyka kanał decyzji i ustawia brak praw do końca generacji. Przy dostępnym wyjściu właściciel potwierdza `closed`. Brak odebranego potwierdzenia to niepewny wynik. Oczekiwanie na zapis potwierdzenia ograniczamy do sekundy. Weryfikacja rodzaju uchwytu nie uwierzytelnia dostawcy danych. Za wyłączny dostęp do potoku odpowiada uruchamiający rodzic. Zakończenie generacji usuwa ustawienia. Automatyczny start bez przypięcia generacji może uruchomić zwykły tryb bez nadzorcy. [Przykład integracyjny](../../tests/Integration/broker_policy.py).

## Granice kontraktu

- Jeden właściciel na SID, sesję Windows i GUID instancji. Nowa generacja przy każdym starcie. Podczas wyścigu mogą przez chwilę działać dodatkowe procesy startujące. Ograniczony dostęp do pipe oraz sprawdzenie PID, sesji i obrazu po obu stronach. Użyj tej samej publikacji i ścieżki. Uruchomienie przez dotnet DLL nie zapewnia odrębnej tożsamości procesu.
- Przyjmujemy wersję 1. Inna wartość `--version` daje protocol_mismatch. Jedna ramka wejściowa na połączenie. Cztery bajty długości little-endian i do 4096 bajtów UTF-8. Nieznane pola i powtórzenia są błędem. Dla CLI measure wejście kończy EOF. Każdy wymiar 1–32767.
- Odrębne adresy do pomiarów i statusu. 16 połączeń pomiarowych i 4 statusowe. Do 8 pomiarów w toku, w tym 1 aktywny handler, do 4 w FIFO i pozostali czekający na zapis. Odpowiedź not_admitted przy pełnej puli pracy. Limit budżetu operacji 2000 ms od jej obsługi na serwerze. Odrębne limity na połączenie i ramkę. Odłączenie sygnalizuje anulowanie. Brak automatycznej powtórki po połączeniu. Timeout nie cofa wykonanej operacji.
- Kod 0 oznacza poprawny wynik, 2 odmowę z JSON na stderr, 3 przerwanie przez Ctrl+C, 1 wewnętrzny błąd wykonania. Trwale zawieszony handler w procesie może powstrzymać zakończenie właściciela. Ten prototyp nie zapewnia izolacji nieufnego kodu ani trwałego odtworzenia sesji.

[Wyniki i ograniczenia IT-0010](../../docs/evidence/IT-0010/results.md) · [Decyzje architektoniczne](../../docs/adr/R01.md)
