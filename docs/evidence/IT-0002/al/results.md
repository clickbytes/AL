# IT-0002 · AL/01 · 2026-12-18

**Próba funkcjonalna PASS, AOT-01 PARTIAL.** Na Windows 10 x64 obie publikacje zwróciły oczekiwane wyniki w 12 z 12 przypadków. Samodzielny EXE AOT działał z pustym otoczeniem plików aplikacji. Na hoście są zainstalowane środowiska uruchomieniowe .NET. Do zamknięcia [kryterium AOT-01](../../../../START.MD) pozostaje uruchomienie na czystym Windows bez osobno zainstalowanego .NET.

## Zakres hipotezy

[Projekt](../../../../spikes/AL.AotProbe/AL.AotProbe.csproj) odwołuje się bezpośrednio do `platform/Abstractions` z ModuleApps 0.3.0. [HEAD](attempt-01/00-head.log) i [porównanie kontraktów z HEAD](attempt-02/06-contracts.log) wiążą próbę z commitem `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`. Użyto [SDK 10.0.403](attempt-01/01-sdk.log) i [środowiska z IT-0001](../../IT-0001/al/environment.md).

W [kompozycji statycznej](../../../../spikes/AL.AotProbe/Program.cs) moduł Grid obsługuje zapytanie `IQuery<int>` przez `IHandler`, a Display odbiera `IEvent` przez `ISubscriber`. Kontrakty operacji wystarczają do tej ścieżki bez dynamicznego hosta. Nie sprawdzano rejestracji przez `IAppModule`, pełnego hosta ani zgodności transportów. Grid odpowiada za wymiary, Display za odebrany wynik, a [EventMailbox](../../../../spikes/AL.AotProbe/EventMailbox.cs) za serializację i dostarczenie zdarzenia. Moduły nie znają kanału.

Kontekst JSON generuje kod dla obu wiadomości. W obu wariantach wyłączono domyślną refleksję JSON. Program sprawdza flagę oraz brak metadanych niezarejestrowanego typu. Każde poprawne wejście sprawdza odmowę drugiego zapisu do jednoelementowego kanału przed odczytem, zachowanie pierwszego zdarzenia i ponowne użycie wolnego miejsca. To próba deterministyczna bez współbieżności.

## Pomiary

[Pierwszy build](attempt-01/02-managed.log) zakończył się CS0117. Poprawiono odczyt z `Console.ReadToEnd()` na `Console.In.ReadToEnd()`. W próbie 02 obie publikacje ukończyły się z kodem 0 bez ostrzeżeń kompilatora, trimowania i AOT.

| Publikacja Release win-x64 | Czas polecenia | Rozmiar EXE | Wynik |
|---|---:|---:|---|
| [Managed](attempt-02/02-managed.log) | 1,32 s | 162 304 B | 12/12 |
| [Native AOT](attempt-02/03-aot.log) | 4,49 s | 2 478 080 B | 12/12 |

Managed wymaga dodatkowych DLL, konfiguracji i środowiska uruchomieniowego. [Manifest](attempt-02/07-manifest.log) zawiera rozmiary i SHA-256 źródeł oraz plików publikacji. Pojedyncze czasy z lokalnymi pamięciami podręcznymi nie rozstrzygają o wydajności.

[Weryfikator](../../../../spikes/AL.AotProbe/verify.py) porównał kod zakończenia, stdout i stderr z oczekiwaniami dla każdego uruchomienia. [Log 24 procesów](attempt-02/05-verify.log) obejmuje trzy poprawne rozmiary, cztery niedozwolone wymiary lub braki pól i pięć błędnych wejść JSON lub naruszeń schematu. Błędy dały kod 2 i właściwą kategorię. Dla AOT skopiowano wyłącznie EXE do nowego katalogu i wskazano ten katalog przez `DOTNET_ROOT` i `DOTNET_ROOT_X64`.

[DUMPBIN /DEPENDENTS](attempt-02/04-native.log) wykazał bezpośrednie importy ADVAPI32.dll, bcrypt.dll, KERNEL32.dll, ole32.dll oraz api-ms-win-crt-{math,heap,string,convert,stdio,runtime,locale}-l1-1-0.dll. Taki spis nie wykrywa wszystkich bibliotek ładowanych dynamicznie.

## Odtworzenie

Z katalogu AL w PowerShell 7 przy przypiętym checkout z IT-0001. Dla nowej publikacji ustawić świeży katalog wyników w TEMP. Oryginały znajdują się w `%TEMP%\AL-IT0002\{managed,aot}\publish\AL.AotProbe\release_win-x64\`.

~~~powershell
$contracts = "$env:TEMP\AL-IT0001"
$art = "$env:TEMP\AL-IT0002-review"
$project = "spikes/AL.AotProbe/AL.AotProbe.csproj"
rtk proxy git -C $contracts rev-parse HEAD
rtk proxy dotnet publish $project -c Release -r win-x64 --self-contained false -p:PublishAot=false "-p:ModuleAppsRoot=$contracts" --artifacts-path "$art\managed"
rtk proxy dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishAot=true "-p:ModuleAppsRoot=$contracts" --artifacts-path "$art\aot"
rtk proxy python spikes/AL.AotProbe/verify.py $art
~~~

**Pozostały dowód dla AOT-01.** Na świeżym obrazie Windows x64 zapisać wersję systemu i potwierdzić brak zainstalowanego współdzielonego runtime .NET na podstawie obrazu, katalogów instalacyjnych i rejestru. Sam brak polecenia dotnet w PATH nie wystarcza. Przenieść tylko natywny EXE, sprawdzić SHA-256 z manifestem, podać na stdin `{"Columns":80,"Rows":24}` i zamknąć wejście. Oczekiwany kod 0 i `cells=1920 overflow=rejected reuse=ok reflection=off`. Powtórzyć dla `{"Columns":0,"Rows":24}` z kodem 2 i `invalid_grid` na stderr. Dołączyć oba logi z identyfikatorem obrazu.
