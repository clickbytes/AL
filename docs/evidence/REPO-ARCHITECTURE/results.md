# Odtworzenie badań architektury AL

Stan roboczy Windows x64, SDK 10.0.403. [Decyzje i ograniczenia architektury](../../plans/REPO-ARCHITECTURE-RESEARCH.md) · [Próby Desktop](../../plans/REPO-DESKTOP-STUDY.md) · [Badanie R02](../../plans/REPO-RUNTIME-STUDY.md)

Komendy PowerShell 7 zakładają katalog główny AL i RTK. Warianty eksperymentalne powstają w osobnych katalogach pod `artifacts`. Skrypty zakładają konkretne źródła z dnia badania. Po wdrożeniu zmian trzeba przejrzeć kotwice podmian. Używać nowych katalogów dla kolejnych prób. Próby GUI wykorzystują losowy `AL_SESSION_INSTANCE`. Nie zmienialiśmy danych użytkownika ani źródeł produkcyjnych.

## Kontrola powtarzalności

Po ujednoliceniu izolacji ponowiliśmy 11 przebiegów. Trzy warianty preferencji, cztery warianty Managera i cztery warianty startu odtworzyły wyniki zapisane w tym katalogu. Dla Toolkit porównaliśmy wiersze scenariusza i potwierdzenie z natywnego EXE, pomijając log kompilatora ze ścieżkami tymczasowymi. Ponowne wyznaczenie grafu odtworzyło oba pliki CSV. Powtórzenie [symulacji migracji R02](Runtime/project_tree.py) dało ten sam JSON. Próby sprawdzają opisany stan źródeł i konkretne środowisko Windows.

```powershell
rtk proxy dotnet run --project tests/Unit/AL.Desktop.Tests -c Release
rtk proxy dotnet run --project tests/Unit/AL.Workspaces.Tests -c Release
rtk proxy python -B -m unittest discover -s tools/r02 -p test_session_runtime.py
```

Oba programy zakończyły się kodem 0, wszystkie cztery testy Pythona przeszły. Desktop Headless sprawdza kontrolki, a programy konsolowe reguły danych. Do odbioru zmian potrzebne będą także opublikowane aplikacje z prawdziwym hostem. Próby eksperymentalne mogą pozostawić w `artifacts` kopie źródeł i wyniki publikacji. Katalogi testowe są oddzielone od katalogów działających instalacji.

## Zależności w TerminalWindow

```powershell
$study = 'docs/evidence/REPO-ARCHITECTURE'
$work = 'artifacts/archRoslyn'
New-Item -ItemType Directory -Path $work -Force | Out-Null
Copy-Item "$study/partial-coupling.csproj.txt" "$work/arch.csproj"
rtk proxy dotnet build src/AL.Desktop -c Release -r win-x64
rtk proxy dotnet build "$work/arch.csproj" -c Release
rtk proxy dotnet run --no-build --project "$work/arch.csproj" -c Release > "$work/edges.csv"
rtk proxy python -B "$study/summarize.py" "$work/edges.csv" "$work/coupling.csv"
```

[Analizator](partial-coupling.cs) używa bibliotek Roslyn z SDK, zestawów z katalogu wynikowego Desktop i wygenerowanych globalnych using. Wymaga poprawnego rozwiązania nazw w badanych 35 częściach. Pomija `obj` i `bin` przy zbieraniu ręcznie pisanych plików. Nie odtwarza całej konfiguracji generatorów, wszystkich warunków kompilacji ani zależności wywoływanych dynamicznie. Używa nazw plików, które w tym zbiorze są jednoznaczne. [Podsumowanie](summarize.py) porównuje zawartość z mapą proponowanych obszarów oraz wyznacza wzajemną osiągalność w grafie. Po realnym wydzieleniu klas potrzebny będzie nowy zbiór porównawczy.

[Odwołania](edges.csv) · [Podział na pliki](coupling.csv). Otrzymaliśmy 802 unikalne wiersze z odwołaniami między częściami, 286 różnych skierowanych par plików, 623 przejścia między obszarami. Bez ośmiu pędzli pozostaje 705 odwołań i jedna grupa 35 plików. Same odwołania do metod łączą w największej wzajemnie osiągalnej grupie 34 pliki.

## Granica projektu AL.Modules.Core

[Skrypt przygotowania](prepare_core.py) kopiuje mały wycinek R01. Z istniejącego [Composition](../../../src/AL.Runtime/Composition) przenosi `ModuleContracts.cs`, `ModuleGraph.cs` i `ModuleHost.cs` do osobnego projektu bez zależności projektowych i pakietów. Pozostawia nazwy typów i namespace. Usuwa z kopii Runtime odwołanie do Resources i zastępuje je odwołaniem do Core. Zawartość AL.Resources w ogóle nie trafia do kopii. To nie dotyczy zależności SessionHost od Resources.

Testy kompozycji używają teraz referencji do projektu zamiast ponownej kompilacji plików źródłowych. W spisie wejść [testu publikacji](../../../tests/PublishedAot/verify_runtime.py) dodaliśmy katalog Core. Sam [skrypt R01](../../../tools/r01/verify.ps1) pozostał bez zmian. W pierwszej próbie build zgłosił CS0122 w [ReceiverFixture.cs](../../../tests/Unit/AL.Runtime.Tests/ReceiverFixture.cs#L22). `ModuleHost` jest wewnętrzny, a dostęp Runtime nie przechodzi automatycznie na Runtime.Tests. Dodaliśmy w kopii `InternalsVisibleTo` dla AL.Runtime.Tests obok AL.Runtime i AL.Composition.Tests. Dostęp obejmuje cały wewnętrzny zbiór typów projektu. Przed akceptacją warto sprawdzić, czy fixture można ograniczyć do fabryki Runtime.

[RuntimeFactory.Create](../../../src/AL.Runtime/RuntimeFactory.cs) nadal rejestruje Grid i Display. Core sprawdza poprawność planu, zależności i zdolności oraz wykonuje cykl życia. Moduły, przekazywanie żądań i zdarzeń, broker oraz integracja z ModuleApps zostają poza Core. Samodzielny `dotnet run` dla AL.Composition.Tests bez właściwości ModuleAppsRoot zakończył się `PASS composition`. Zestaw standardowy przeszedł raz z niezmienionym testem przeciążenia. [Wyciąg ze standardowego R01](core-result.txt) obejmuje 47 par i 94 wyniki procesów. Porównanie sprawdza zarządzany i natywny wariant **po wydzieleniu**. Nie porównuje bajtów dwóch wersji sprzed i po zmianie. Próba łączy wydzielenie projektu z usunięciem referencji i zmianą sposobu kompilacji testów, więc nie przypisuje przyspieszenia żadnej z nich.

```powershell
$study = 'docs/evidence/REPO-ARCHITECTURE'
$modules = (Resolve-Path 'artifacts/dsModuleApps').Path
rtk proxy python -B "$study/prepare_core.py" artifacts/core-study
rtk proxy dotnet run --project artifacts/core-study/tests/Unit/AL.Composition.Tests -c Release
rtk proxy pwsh -NoProfile -File artifacts/core-study/tools/r01/verify.ps1 -ModuleAppsRoot $modules
rtk proxy pwsh -NoProfile -File artifacts/core-study/tools/r01/verify.ps1 -ModuleAppsRoot $modules -Full
```

Zmienna `$modules` wskazuje na istniejący checkout ModuleApps 0.3.0 z SHA `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e` i czystym `platform/Abstractions`. Ścieżka w przykładzie jest lokalna. R01 sprawdza SHA i stan plików przed budowaniem. Wymagane są narzędzia Native AOT dla Windows x64.

## Dlaczego pełny przebieg R01 wymaga osobnego odbioru

Dwie próby `-Full` na kopii z Core zatrzymały się przed dodatkowymi testami, w zwykłym teście zarządzanym [BrokerPressure.Saturation](../../../tests/Unit/AL.Runtime.Tests/BrokerPressure.cs#L108). Porównaliśmy kolejno bazę i kopię z Core, potem kopię i bazę, na koniec ponownie bazę i kopię. W każdym z sześciu przebiegów wystąpiło anulowanie w tym samym miejscu. Po trzy dalsze uruchomienia wersji z diagnostyką, rejestracją właściciela oraz rozdzieleniem klientów pozwoliły odróżnić etapy operacji. [15 prób](pressure.csv) · [Kod diagnostyczny](observe_pressure.py). Puste kolumny oznaczają brak odczytu lub brak danej kategorii w diagnostyce.

| Próba | Wynik | Co można stwierdzić |
|---|---|---|
| Oryginał i Core, 16 klientów naraz | 0/3 i 0/3 w serii porównawczej | Niepowodzenie odtwarza się też bez wydzielenia projektu. Wcześniejszy poprawny przebieg wyklucza stałą awarię w każdym uruchomieniu. |
| Core z obserwacją przy anulowaniu | 8 operacji w toku, 4–5 odmów przyjęcia, 3–4 owner_unavailable | Zewnętrzny token pozostawał aktywny. Lokalny limit 1200 ms upływał zanim test zobaczył wymagane osiem odmów. |
| Plus rejestracja właściciela | 8 operacji w toku, 4–5 odmów, 3–4 owner_busy | Marker zmienia klasyfikację nieudanego połączenia. Nie zapewnia przyjęcia transportowego. |
| Core z dwiema grupami po 8 bez zmiany limitów produkcyjnych | 3/3, zawsze 8 w toku, 8 odmów, status ok, 8 zakończonych | Przy uprzednim zajęciu miejsc można sprawdzić zachowanie pełnego limitu. Mniejszy jednoczesny napływ połączeń zmienia warunki eksperymentu. |

[BrokerClient.CallAsync](../../../src/AL.Runtime/Broker/BrokerClient.cs#L14) ma 100 ms na pierwsze połączenie. Dla wskazanej generacji [OwnerElection.Decide](../../../src/AL.Runtime/Broker/OwnerElection.cs#L33) rozróżnia zajętego i nieobecnego właściciela. Test wywołuje bezpośrednio `ListenAsync`, pomijając rejestrację z [RunAsync](../../../src/AL.Runtime/Broker/BrokerServer.cs#L12). W obu przypadkach klient może zakończyć się przed wykonaniem żądania. Pętla testu liczy wyłącznie odpowiedzi `not_admitted`, więc utrata jednego klienta na etapie połączenia uniemożliwia uzyskanie oczekiwanej sumy.

**Wniosek dla testów.** Zachować osobną próbę 16 równoczesnych połączeń z rzeczywistym właścicielem i jawnym rozliczeniem błędów połączenia oraz odpowiedzi serwera. Drugą próbę uruchamiać po potwierdzonym zajęciu ośmiu miejsc, badając limit i dostępność kanału statusu. Oddzielnie mierzyć czas nawiązania połączenia. Wyniku `owner_busy` nie wolno liczyć jako `not_admitted`. Nie zmienialiśmy limitu produktu ani reguł wyboru właściciela. Badanie nie rozstrzyga, który składnik systemu powoduje przekroczenie czasu połączenia.

```powershell
rtk proxy python -B "$study/observe_pressure.py" artifacts/pressure-observed
rtk proxy python -B "$study/observe_pressure.py" artifacts/pressure-registered --register
rtk proxy python -B "$study/observe_pressure.py" artifacts/pressure-waves --waves
foreach ($variant in 'observed','registered','waves') {
    $project = "artifacts/pressure-$variant/tests/Unit/AL.Runtime.Tests"
    rtk proxy dotnet build $project -c Release "-p:ModuleAppsRoot=$modules"
    foreach ($trial in 1..3) {
        rtk proxy "$project/bin/Release/net10.0/AL.Runtime.Tests.exe"
        Write-Output "$variant $trial $LASTEXITCODE"
    }
}
rtk proxy pwsh -NoProfile -File artifacts/pressure-waves/tools/r01/verify.ps1 -ModuleAppsRoot $modules -Full
```

### Przebieg rozszerzony na wariancie z dwiema grupami

Polecenie R01 `-Full` w wariancie `--waves` zakończyło się kodem 0. [Wyciąg z logu wraz z pomiarem bezczynności](core-waves.txt). Dla managed i Native AOT uzyskaliśmy po 330 odpowiedzi w próbach przepływu, 120 w próbach transportu oraz po 30 odtworzeń w każdej z dwóch prób odzyskiwania. Walidator odtworzył sześć prób równoczesnego uruchomienia, 54 wyniki klientów i 12 zakończeń właściciela. W około 60-sekundowych pomiarach bezczynności brokera Runtime największe zaobserwowane wartości prywatnej pamięci wyniosły 5,72 MiB dla managed i 2,31 MiB dla AOT. Oba warianty zmieściły się w sprawdzanych progach 30 MiB i 0,2% średniego użycia CPU całej maszyny. To pomiar brokera Runtime, bez aplikacji Desktop i procesów terminali. Brak pomiaru porównawczego sprzed wydzielenia Core uniemożliwia przypisanie mu zmiany wydajności.

**Granica wyniku.** Przeszedł zestaw z eksperymentalną zmianą sposobu uruchomienia 16 klientów w jednym teście. Oryginalny test równoczesnego napływu pozostaje nierozstrzygnięty. Opcja `-Sandbox` i próba R02 z żywym hostem po przenosinach nie były częścią tego przebiegu.

## Wybór workspace przy starcie

[Próba](Startup/startup.py) wywołuje w zarządzanym zestawie Desktop prywatne metody [StartupWorkspace i RememberWorkspace](../../../src/AL.Desktop/TerminalWindow.Startup.cs#L38) przez refleksję z programu testowego. Używa [rzeczywistego magazynu](../../../src/AL.Workspaces/WorkspaceSnapshotStore.cs#L10), osobnych plików SQLite oraz losowego GUID. Nie uruchamia hosta. [Scenariusz](Startup/Startup.cs.txt) · [Wariant znacznika](Startup/marker.py) · [Cztery wyniki](Startup/results.txt).

```powershell
$probe = 'docs/evidence/REPO-ARCHITECTURE/Startup/startup.py'
rtk proxy python -B $probe
rtk proxy python -B $probe --system-temp
rtk proxy python -B $probe --explicit-time
rtk proxy python -B $probe --explicit-time --system-temp
```

1. Wstawiamy B z czasem 10 s i A z czasem 5 s względem wspólnej daty. Ostatni zapis należy do A, a najnowsza migawka do B. Aplikacja wybiera B. Potwierdza to sortowanie po czasie utworzenia. Przy takim samym czasie wygrywa większy tekstowy identyfikator migawki, nawet jeśli został zapisany pierwszy.
2. Przy zamykaniu [FlushPendingLayoutAsync](../../../src/AL.Desktop/TerminalWindow.Snapshots.cs#L60) może zapamiętać A bez ponownego zapisu całego układu. Kontrolujemy czas modyfikacji pliku na 9 s. Pierwsze oczekiwanie B w katalogu pod repozytorium zawiodło. Zmierzyliśmy rzeczywisty czas po operacji. W katalogu pod repozytorium było 10 s, a w systemowym tymczasowym 9 s. Porównanie dopuszcza równość, więc z identycznym zamiarem uzyskaliśmy A oraz B. Nie zakładamy typu systemu plików i nie przenosimy tego wyniku automatycznie na profil użytkownika. Przy ponowieniu testu na innym dysku różnica może zniknąć.
3. W kopii zapisaliśmy `v2|<32 znaki ID>|<19 cyfr czasu UTC w tickach>` w tym samym atomowo podmienianym pliku. Zegar jest podstawiony wyłącznie w kopii. Obie lokalizacje wybrały B przy 9 s oraz A przy 10 s i później. Odczyt starego znacznika nadal działa. Błędne ticki i nieznany nagłówek kierują do reguły katalogu. Zmiana nie wymaga migracji bazy danych. Starszy Desktop ignoruje dłuższy plik, co przy cofnięciu wersji może zmienić wybór. Przed przyjęciem rozstrzygnąć tę zgodność, zapis równoległy, skok zegara i odczyt ograniczony do maksymalnego rozmiaru z jednego uchwytu. Zegar statyczny w próbie służy wyłącznie deterministycznym testom.
4. W osobnym kroku ustawiamy w jedynym rekordzie B wersję **migawki** 999. B pozostaje najnowszym workspace, choć nie ma zgodnego układu. A jest nadal czytelny. Nowszy prawidłowy znacznik A wygrywa. Dodanie starszej zgodnej migawki B umożliwia odtworzenie w obrębie B. Oznacza to, że wybór workspace i wyszukanie zgodnego układu należy testować osobno. Nie zmienialiśmy wersji bazy użytkownika.
5. Obecne testy `AL.Desktop.Tests` oraz `AL.Workspaces.Tests` zakończyły się kodem 0. Pokrywają kolejkę, izolację katalogów, migracje, brak miejsca, 12 równoległych pierwszych zapisów oraz retencję przy odwrotnej kolejności 11 migawek. Próba wyżej rozszerza je o kolejność między plikiem i SQLite. Brakuje jeszcze próby dwóch niezależnych procesów zamykających okna tego samego workspace w rzeczywistej instalacji.

Preferencje i Manager korzystają z [tego samego izolatora projektów](desktop_trial.py). Instrukcje i ograniczenia są w [badaniu Desktop](../../plans/REPO-DESKTOP-STUDY.md).
