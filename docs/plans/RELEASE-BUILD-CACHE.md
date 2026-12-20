# Szybszy build AL Desktop

## Stan i wyniki researchu

Launcher Windows sprawdza aktualny cache całej paczki przed uruchomieniem publikatora. Po zmianie dowolnego wejścia produkcyjnego wykonuje nową publikację Desktop i SessionHost. `-Parallel` uruchamia dwie publikacje równolegle pod osobnymi `--artifacts-path`. [run.ps1](../../run.ps1) · [current_release.py](../../tools/r02/current_release.py) · [publish.py](../../tools/r02/publish.py)

Instalator rozróżnia kompatybilność żywego hosta i zgodność nowej paczki. Identyfikator środowiska hosta obejmuje wejścia hosta i protokołu, wspólne pliki, SDK, kontrakt kompilatora oraz paczki hosta. Zmiana samego Desktop może już zachować żywego hosta, choć publikator nadal kompiluje go ponownie. Cache aplikacji powinien mieć osobne klucze publikacji i korzystać z istniejącej decyzji instalatora o zgodności. [runtime.py](../../tools/r02/Installation/runtime.py) · [compatibility.py](../../tools/r02/Installation/compatibility.py)

| Obserwacja lokalna | Wynik | Interpretacja |
|---|---:|---|
| Pełny pakiet, kliknięcie cache | 0,54 s | Kompilatory pominięte. |
| Jedna para zimnych publikacji sekwencyjnej i równoległej | 110,2 s i 41,4 s | Obie paczki zaliczyły manifest i self-test. Odcinki samego Desktop wyniosły 75,4 s i 40,9 s. Zmienność warunków nie pozwala przypisać całej różnicy równoległości. |
| Katalogi uruchomień przy poprzednim przeglądzie dysku | 14,77 GiB | Miarę kolekcji historycznej oddzielamy od szczytu nowego builda. |

- MSBuild potrafi uruchamiać projekty równolegle przez `-maxcpucount`. Przy dwóch osobnych publikacjach oba procesy mogą też rywalizować o zasoby. Strojenie liczby workerów wymaga pomiaru, a nie samej liczby rdzeni. [Microsoft Learn · równoległe projekty](https://learn.microsoft.com/en-us/visualstudio/msbuild/building-multiple-projects-in-parallel-with-msbuild)
- Inkrementalność targetów MSBuild opiera się m.in. na zadeklarowanych wejściach, wyjściach i czasach plików. Prywatny katalog budowany od zera nie korzysta z historii wykonania. Trwały katalog kompilacji będzie rozważany dla trybu lokalnego managed, z zachowaniem czystej publikacji przy cache miss Release. [Microsoft Learn · incremental builds](https://learn.microsoft.com/en-us/visualstudio/msbuild/incremental-builds)
- Kompilacja .NET i publikacja Native AOT mają różny zakres walidacji. Przyspieszony przebieg managed służy do iteracji, a zgodność z Native AOT nadal potwierdza publikacja z analizatorami i testy. [Microsoft Learn · Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
- Pliki blokady stabilizują rozwiązywanie grafu NuGet. AL już używa locked mode dla obu aplikacji produkcyjnych. Klucz publikacji powinien uwzględniać również rzeczywisty SDK, narzędzia hosta oraz argumenty i zależności natywne. [Microsoft Learn · PackageReference i lock file](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files) · [build_contract.py](../../tools/r02/Release/build_contract.py)

## Kolejność wdrożenia

```mermaid
flowchart TD
    M["B0 · pomiary i graf wejść"] --> K["B1 · osobne klucze Desktop i SessionHost"]
    K --> C["B2 · cache publikacji i bezpieczne składanie paczki"]
    C --> L["B3 · launcher, limity dysku i raport trafień"]
    L --> V["B4 · regresja Native AOT i ciągłość sesji"]
    M --> D["B5 · próba przyrostowego trybu managed"]
    D --> V2["B6 · decyzja o włączeniu trybu managed"]
```

### B0 · pomiary i inwentaryzacja

1. Rozszerzyć [build_output.py](../../tools/r02/Release/build_output.py) o czasy publikacji i ponowień, z etykietą programu. W [publish.py](../../tools/r02/publish.py) mierzyć osobno izolację źródeł, publikację każdego programu, składanie i pieczętowanie. W [run.ps1](../../run.ps1) mierzyć sprawdzenie cache i instalację. Log w JSON oraz krótka informacja w konsoli.
2. Dla każdej próby zapisać rewizję, SDK i narzędzia, liczbę procesorów, obciążenie i dostępne miejsce. Zmierzyć co najmniej trzy pary A/A i pięć par A/B w naprzemiennej kolejności. Zapisać wyniki błędów oraz najwyższe zaobserwowane użycie dysku i pamięci procesu wraz z potomkami. Binlog tylko do diagnostyki w lokalnym katalogu. [Microsoft Learn · logi MSBuild](https://learn.microsoft.com/en-us/visualstudio/ide/msbuild-logs)
3. Rozróżnić cache paczki, cache aplikacji i rozgrzane przywracanie NuGet. Wykonać cztery scenariusze na tym samym SDK i dysku. Czysta publikacja, ponowne uruchomienie, zmiana wyłącznie w UI, zmiana kontraktu współdzielonego.

### B1 · klucze publikacji

1. [Release/projects.py](../../tools/r02/Release/projects.py) i [Release/sources.py](../../tools/r02/Release/sources.py) mają katalog projektów, własność ścieżek i sprawdzanie referencji. Dodać obliczenie przechodniego zbioru wejść dla konkretnego projektu z uwzględnieniem MSBuild, importów i katalogów wspólnych. Zweryfikować zestaw przez istniejący audyt wejść. Nowa lub nieznana zależność ma powodować bezpieczną przebudowę.
2. Nowy `Release/app_cache.py` wyprowadza klucz z wersji formatu, identyfikatora projektu, zawartości wejść, grafu zależności, SDK, linkerów i narzędzi natywnych, RID, konfiguracji, flag oraz przypiętych danych zewnętrznych. Klucz usuwa wyłącznie zmienność ścieżek tymczasowych, której brak wpływu potwierdzono. Początkowo dla niejednoznacznych wejść zachować nadmiarową invalidację.
3. Przetestować zmianę pliku UI, hosta, protokołu, lock file, importu, bridge Core i opcji kompilatora. Przetestować usunięcie pliku i zmianę wersji narzędzi. Klucz intuicyjnie podobny do klucza instancji hosta ma własną semantykę i testy.

### B2 · cache i pakowanie

1. Po udanej publikacji zapisać manifest kompletnego wyniku aplikacji i jej metadane. Początkowo cache tylko lokalny dla checkoutu i tylko dla produkcyjnego Release. Zapis do prywatnego katalogu, walidacja i atomowe udostępnienie pod kluczem. Równoczesne procesy używają kontroli zapisu per klucz.
2. [publish.py](../../tools/r02/publish.py) odczytuje cache osobno dla Desktop i hosta. Uszkodzony, niekompletny lub niezgodny wpis powoduje cache miss. Po obu trafieniach lub publikacjach użyć tej samej kolejności składania, sprawdzania kolizji, dołączania licencji, manifestów i przypięcia obrazów co dziś.
3. Przenieść odczyt wymaganych metadanych kompilacji hosta z `obj/project.assets.json` do struktury wyniku aplikacji. Inaczej trafienie cache wymagałoby pozostawienia plików pośrednich. Zachować zakres walidacji `verified_release` i format runtime albo jawnie wprowadzić migrację. [current_release.py](../../tools/r02/current_release.py)

### B3 i B4 · launcher, utrzymanie i odbiór

1. Zachować kolejność decyzji w `run.ps1`. Najpierw kompletna zgodna paczka, potem cache aplikacji, na końcu kompilacja brakujących programów. `-Parallel` pomaga, gdy trzeba zbudować oba. Pokazać osobny powód każdego nietrafienia.
2. Dodać raport rozmiarów i czyszczenie najstarszych zamkniętych wpisów nowego cache według konfigurowalnego budżetu. Pomijać wpisy używane przez aktualną publikację, zablokowane i poza dedykowanym katalogiem. Katalogi sesji, zainstalowane runtime i starsze publikacje obsługiwać oddzielnie. Pierwsze uruchomienie funkcji czyszczenia ma wykazywać plan i liczbę odzyskiwanych bajtów.
   - **Stan 2026-12-20.** Wdrożone w wersji bazowej, jeszcze bez cache wpisów B2. [publish.py](../../tools/r02/publish.py) usuwa pośrednie pliki kompilatora po każdej publikacji, także nieudanej (flaga `--keep-intermediates`, katalog roboczy `--work-dir`). [prune.py](../../tools/r02/prune.py) z regułami w [retention.py](../../tools/r02/Maintenance/retention.py) planuje i usuwa stare wpisy `run-*`, etapy testowe, generacje `session-runtime` i katalogi tymczasowe `AL-*`. Domyślnie tylko plan, kasowanie wymaga `--apply`. `run.ps1` po udanym starcie czyści wyłącznie własne, nieużywane wpisy. Zasady i pomiar: [DISK-HYGIENE-01](../evidence/DISK-HYGIENE-01/results.md).
3. Bramka poprawności obejmuje tamper, przerwaną publikację, dwa launchery naraz, niski stan dysku, zakleszczenie wpisu i brak zależności. Uruchomić testy narzędzi i całą regresję Windows AOT. Dla zmiany UI wykazać zero wywołań publikatora hosta i ciągłość PID, generacji i testowego terminala. Dla zmiany backendu sprawdzić podział generacji i powrót przez klienta poprzedniej wersji.
4. Bramka wydajności dla zimnej i ciepłej ścieżki obejmuje czasy, liczbę uruchomień `dotnet publish` oraz koszt dyskowy. Po zmianie UI sukces oznacza pominięcie publikacji hosta i niższą medianę całego przebiegu, bez pogorszenia poprawności. Po zmianie protokołu oczekujemy ponownej publikacji obu programów.

### B5 i B6 · opcjonalny tryb managed

1. W osobnym prototypie zbudować Desktop przez `dotnet build` i uruchomić go przeciw testowej kopii zgodnego hosta. Nowy katalog i profil deweloperski mają własne przypięcie obrazów, manifest, stan workspace i identyfikator instancji. Sprawdzić również przypięcie plików managed wymaganych do uruchomienia. Produkcyjny launcher i zasady uwierzytelnienia hosta zachowują swój kontrakt. [Installation.cs](../../src/Sessions/AL.Session.Transport/Installation.cs) · [ImagePins.cs](../../src/Sessions/AL.Session.Transport/ImagePins.cs)
2. Dopiero po próbie sesji i zgodności dodać jawny wpis `-Dev`. Stabilny katalog kompilacji rozdzielić według konfiguracji, SDK i RID. Mierzyć także częściowy build po zmianie pojedynczego widoku, aby odróżnić zysk managed od inkrementalności.
3. Odbiór obejmuje dopasowanie natywnych DLL, testy wspólnego protokołu, przywracanie profilu i brak oddziaływania na normalne sesje. Testy wersji końcowej pozostają Native AOT. Tryb managed publikować w launcherze po uzyskaniu przewagi czasowej i przejściu testu izolacji.

W tej iteracji powstał research i plan. Implementacja zaczyna się od B0, z korzystaniem z RTK i istniejącego indeksu CodeGraph.
