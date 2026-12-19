# AL · Przenoszenie projektów a wznowienie sesji

## Decyzja dla obecnego drzewa

Pierwszy etap obejmuje foldery rozwiązania oraz porządkowanie wnętrza `AL.Desktop`, `AL.Workspaces` i `AL.Commands` pod dotychczasowymi katalogami projektów. Przy zmianach pozostałych katalogów R02 trzeba zaplanować przejście na nowy runtime. Koszt takiego przejścia ponosi użytkownik, który w nowym Desktop zobaczy pusty katalog i będzie musiał otworzyć wcześniejszy host. Grupowałbym zmiany wymagające tego przejścia w jednym wydaniu dystrybuowanym użytkownikom. Każdy etap nadal można testować oddzielnie w izolacji.

**Korekta do [planu drzewa](REPO-TREE.md)**. Zachować punkt wejścia `tools/r02/hosts.ps1` pod obecną ścieżką, także po przeniesieniu jego wnętrza. Starszy Desktop sprawdza istnienie tego pliku i wywołuje go bezpośrednio. Sama aktualizacja ścieżek w nowym launcherze pozostawiłaby starsze klienty z niedziałającą przeglądarką hostów. [HostBrowser.Checkout i RunAsync](../../src/AL.Desktop/HostBrowser.cs#L25) · [run.ps1](../../run.ps1#L17) · [obliczenie katalogu w hosts.ps1](../../tools/r02/hosts.ps1#L5)

## Pomiar na opublikowanym AL

Próba z 19.12.2026 na Windows x64, SDK 10.0.403. `current_release.verified_release` potwierdził zgodność lokalnego wydania `AVALONIA-Manager-modal04` z bieżącym drzewem. Użyłem plików `inputs.json`, `app.json`, `runtime-build.json` oraz kopii źródeł z publikacji. [Skrypt próby](../evidence/REPO-ARCHITECTURE/Runtime/project_tree.py) · [wynik z pełnymi SHA-256 wejść](../evidence/REPO-ARCHITECTURE/Runtime/result.json) · [mapa CSV](REPO-TREE-MAP.csv)

Repozytorium zawiera 13 projektów produkcyjnych. Publikacja R02 obejmuje **11 katalogów produkcyjnych i 3 katalogi testowe**. Dwa projekty spoza tej publikacji to `AL.Runtime` i `AL.Contracts`. W wariancie `--tests` doszły `AL.SessionProbe`, `TerminalFixture` i `ExternalWorkerFixture`. Mapa objęła 207 plików produkcyjnych i 18 plików testowych. Przed poprawianiem referencji skrypt sprawdził zgodność każdego z 225 plików z oryginalnym skrótem. Do eksperymentu wystarczył katalog tymczasowy.

| Zmienna eksperymentu | Liczba zmienionych ścieżek | Wynik `fingerprint` skrócony do nazwy katalogu |
|---|---:|---|
| Wydanie odniesienia | 0 | `4e73bfb3443b672ba6928c43` |
| Podfoldery i nazwy plików trzech projektów UI przy dotychczasowych korzeniach | 134 | `4e73bfb3443b672ba6928c43` |
| Podfoldery i nazwy plików pozostałych ośmiu projektów przy dotychczasowych korzeniach | 42 | `a48e4f033a326238f41f85ed` |
| Przeniesienie tylko trzech projektów UI według CSV | 143 | `0c7f409d27ede49ba245c6da` |
| Cały spis R02 po przeniesieniu według CSV | 225 | błąd `missing host inputs` |
| Hipotetyczny dodatkowy LF na końcu `publish.py`, wstawiony do skrótu wydawcy | 0 | `d2b838cd42621d3ac7eebe97` |
| Hipotetyczny `Directory.Build.props` spoza `src/` dopisany do spisu wejść | 0 | `4e73bfb3443b672ba6928c43` |
| Naprawione referencje projektów, klucze plików zmapowane z powrotem do starych nazw | 0 widzianych przez funkcję | `695ee473bd413ba7ff5d6622` |

Warianty zmieniają po jednej grupie wejść. Skrypt zachowuje manifest natywnych plików i dane budowy z wersji odniesienia, z wyjątkiem jawnie opisanej próby wydawcy. Wyniki mierzą klasyfikację wejść i zachowanie istniejącej funkcji. Zgodność binarna, poprawność aktualizacji sesji oraz stabilność nowego wydania wymagają oddzielnego uruchomienia AOT. Próba z plikiem props pokazuje granicę mechanizmu na przyszłość. Dzisiejszy izolator w ogóle go nie kopiuje.

### Co przestałoby działać w kolejności wykonania

1. Po rzutowaniu plików na CSV wszystkie 14 pozycji `source_directories(True)` wskazywało brakujące katalogi. Wywołanie `current_sources` w kopii zakończyło się przy `src/AL.Extensions`. Pierwszy problem występuje już podczas sprawdzania cache. Wywołanie samego `fingerprint` na zmapowanych wejściach służyło zbadaniu kolejnego etapu. [Selektor](../../tools/r02/current_release.py#L10) · [izolator](../../tools/r02/publish.py#L63)
2. MSBuild po mapowaniu, przy `Configuration=Release`, `RuntimeIdentifier=win-x64` i `PublishAot=true`, rozwiązał 4 z 17 referencji produkcyjnych i 0 z 4 testowych. Naprawa względnych `ProjectReference` w pięciu kopiach plików projektów dała 21/21 poprawnych krawędzi. Skrypt porównał każdą parę źródło–cel z oczekiwanym grafem. Pięć plików należy do Desktop, SessionHost, Terminal, SessionProbe i ExternalWorkerFixture. To pomiar wybranego zbioru R02 przez `-getItem:ProjectReference`. Do sprawdzenia pozostają restore, importy, generatory, zawartość pakietów i wykonanie.
3. Nawet przy mapowaniu identyfikatorów plików wstecz korekta treści `AL.SessionHost.csproj` i `AL.Terminal.csproj` zmienia klucz. Dodatkowo `runtime_build` wlicza skrót całego skryptu publikacji. Samo wdrożenie mechanizmu migracji zmienia więc w v1 zarówno ocenę aktualności starego wydania, jak i katalog nowego hosta. [Dane budowy](../../tools/r02/publish.py#L141) · [reguła zgodności](../../tools/r02/session_runtime.py#L23)
4. `run.ps1` wybiera katalog po prefiksie klucza. Instalator weryfikuje pełną wartość w `session.runtime`, plik hosta z lokalnym pinem, zależności natywne i rejestr obrazów Desktop. Nazwa mutexu i potoków zależy również od pełnej ścieżki instalacji, użytkownika, sesji Windows i instancji. Desktop wyznacza osobny katalog danych ze ścieżki instalacji z wyjątkiem jawnego przypisania starszego katalogu i tymczasowej instancji testów. Nawet identyczny klucz po skopiowaniu checkoutu do innego katalogu oznacza inną instalację. [Instalacja](../../tools/r02/session_runtime.py#L95) · [Installation](../../src/AL.Session.Transport/Installation.cs#L19) · [WorkspaceStorage](../../src/AL.Desktop/WorkspaceStorage.cs#L23)

## Granice v2

| Odpowiedzialność | Proponowany właściciel | Zasada |
|---|---|---|
| Fizyczne położenie | `tools/r02/Release/projects.json` i jeden czytnik | Stabilny identyfikator, ścieżka projektu, role, wejścia poza katalogiem. Jednoznaczność po normalizacji ścieżek Windows. |
| Kompletność publikacji | `publish.isolate` oraz kontrola przed publikacją | Ocenić domknięcia Desktop, SessionHost i opcjonalnych testów dla rzeczywistych właściwości MSBuild. Porównać wejścia kompilacji, importy i konfigurację przed i po izolacji. Jawne reguły dla SDK, pakietów i plików generowanych. Brak lub nieznana rola zatrzymują publikację. |
| Aktualność cache | `current_release.verified_release` | Pełne ścieżki fizyczne, zawartość, mapa projektów, kod wywołanego wydawcy wraz z importowanymi modułami, konfiguracja i narzędzia. Nowy układ wymusza ponowne zbudowanie. |
| Zgodność działającego hosta | `session_runtime.fingerprint` | Jawny format, dane hosta i protokołu, zależności współdzielone, SDK, opcje budowy, pakiety i wersja reguł publikacji hosta. Pozostawić `AL.Session.Client` w zbiorze zgodności. Sam graf hosta pominąłby tę bibliotekę. Wyłączyć wyłącznie dowiedzione zależności UI. |
| Rejestracja i uruchamianie | `session_runtime.install`, `ImagePins` | Zachować weryfikację plików, rejestr klientów i atomową publikację. W razie niezgodności przerwać użycie danej instalacji. |

Wersja minimalna zachowuje konserwatywną rotację przy zmianie wejść backendu i ogranicza pracę do folderów rozwiązania oraz zmian UI. Wersja docelowa dodaje katalog projektów i rozdziela cache od zgodności. Koszt obsługi kolejnego formatu uzasadniają fizyczne przenosiny całych projektów. Ignorowanie wszystkich nazw plików blokuje wykrywanie zmian ich roli. Pojedynczy ręczny numer wersji protokołu pomija zmiany semantyki uruchamiania lub składników natywnych. Wariant oparty wyłącznie na skrócie binarki hosta łatwo obraca instalację po dwóch niezależnych publikacjach AOT. W obecnym teście [aktualizacji](../evidence/AVALONIA-SESSIONS/PaneFeedback/upgrade.json) dwa różne obrazy hosta towarzyszyły jednej działającej powłoce.

## Migracja, odbiór i wycofanie

1. Zachować stałe punkty uruchamiania `run.ps1`, `run.sh`, `tools/r02/hosts.ps1`. Zmianę ścieżki selektora powiązać z importami `session_runtime.py`, `runtime_probe.py` i testami. Przejrzeć [verify_publication](../../tools/r02/verify_publication.py#L21), [verify_recovery](../../tools/r02/verify_recovery.py#L21), [check_scope](../../tools/r02/check_scope.py#L34), `publish.licenses`, ścieżki fixture i rozpoznawanie korzenia po `$PSScriptRoot`.
2. Przygotować walidator mapy poza aktualnym `publish.py`. Uruchamiać go równolegle z v1 na dotychczasowym układzie i proponowanym drzewie. Brakujący projekt, nieopisany import, niejednoznaczna ścieżka lub zmieniony kontrakt muszą zostać wykryte. Weryfikować także osobno konfigurację Debug, która korzysta z osobnego katalogu kompilacji.
3. Opublikować dwie wersje z tym samym wydawcą i różnymi źródłami UI. Próbę akceptuje zachowanie PID i czasu startu właściciela oraz powłoki, identyfikatora i generacji sesji, wzrost licznika, offsetu i epoki oraz potwierdzony zapis. [runtime_probe.exercise](../../tools/r02/runtime_probe.py#L16) ustawia GUID i korzysta z własnej instalacji. Do odbioru katalogu potrzebna jest osobna próba w izolowanym profilu Windows, bo GUID omija zwykłą ścieżkę `CatalogFolder`.
4. Przy zmianie wydawcy zaplanować jednorazowe utworzenie nowej instalacji. Aktualny `runtime_probe` sprawdza obie paczki bieżącym wydawcą i wymaga wspólnego katalogu. Dla pary v1/v2 potrzebna jest druga próba z walidatorem odpowiedniego wydania dla każdej paczki. Po uruchomieniu v2 otworzyć starszy host przez `-ReconnectHost`, porównać PID, czas startu i znaczniki powłoki. Wymagać, aby spóźniony zapis z v1 pozostał w katalogu v1.
5. Wycofanie przywraca poprzedni launcher i zgodne, zweryfikowane artefakty w ich oryginalnej lokalizacji. Sprawdzić starszy i nowszy katalog po zapisach obu instancji. Pliki procesu, piny i bazy użytkownika należą do ich własnych generacji.

## Powtórzenie pomiaru

Z katalogu głównego AL, dla zaufanej lokalnej kompilacji z `--tests` i źródeł zgodnych z bieżącym checkoutem. Podmienić ostatni argument na aktualny katalog wydania. Próba wymaga Windows i .NET SDK oraz korzysta z katalogu tymczasowego. Zwraca JSON na standardowe wyjście.

```powershell
rtk proxy python -B docs/evidence/REPO-ARCHITECTURE/Runtime/project_tree.py artifacts/AVALONIA-Manager-modal04
rtk proxy python -B -m unittest discover -s tools/r02 -p test_session_runtime.py
```

Wynik testów v1 w tym przebiegu wynosił 4/4. Skrypt bada konkretną mapę i prostą postać względnych odwołań XML w bieżącym R02. Dla nowych konstrukcji MSBuild trzeba rozbudować walidację i ponowić próbę. Testy z żywym hostem po migracji pozostają kryteriami przyszłego wdrożenia.
