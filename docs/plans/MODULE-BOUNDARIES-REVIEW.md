# Granice modułów AL i wzorce z ModuleApps

21 grudnia 2026 · analiza robocza · AL `f7bdb60` · ModuleApps `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`

**Decyzja proponowana.** Zostawić dwa procesy produktu i statyczną kompozycję sesji. W Desktop wydzielać funkcje według właściciela stanu, skutku operacji i czasu życia. Pierwsze zmiany mieszczą się w istniejących projektach. Współdzielić reguły, deklaracje, elementy UI i scenariusze testowe na różnych poziomach. Sam fakt istnienia dwóch podobnych klas nie wystarcza do utworzenia modułu.

Najlepszy mały eksperyment to przechodzenie po zapisanym układzie. Najlepszy sprawdzian architektury modułowej to monitoring w dwóch oknach. Największą ochronę kompatybilności daje porównywanie operacji klienta i hosta ze znanym zestawem tras.

## 1. Co mówią pomiary

### Projekty i zależności

Analiza jawnych `ProjectReference` w `src` wykazała 14 projektów produkcyjnych, 20 wewnętrznych krawędzi i dwa odwołania do zewnętrznego Abstractions. Graf wewnętrzny ma porządek topologiczny. W `tests` jest 21 projektów. [Walidator rozwiązania](../../tools/r02/Validation/solution.py) przeszedł dla bieżącego drzewa.

| Perspektywa | Ustalenie | Konsekwencja |
|---|---|---|
| Referencje bezpośrednie obu aplikacji | Obie wskazują na Discovery, Extensions i Session.Contracts | To obecne miejsca wspólnego języka produktów. |
| Domknięcie referencji | Dochodzi Session.Transport przez Session.Client w Desktop | Zakaz importu transportu do UI trzeba badać osobno od grafu projektów. Zależność przechodnia może udostępniać typy. |
| Funkcje | Jedyna referencja funkcja → funkcja to Workspaces → Discovery. `ResumeSqliteStore` implementuje port z Discovery | Dobry przykład zależności od kontraktu konsumenta. Wydzielenie całego Discovery do wspólnego projektu nie daje tu korzyści. |
| Kompozycja | AL.Modules.Core ma wewnętrzne API dostępne dla Runtime, SessionHost i dwóch testów | Wpięcie go do okien wymagałoby decyzji o dostępności, wątkach i cyklu życia. |
| Wydanie | Workspaces i Commands mają rolę frontend. Discovery, Extensions i Resources mają rolę host. Session.Client ma rolę protocol | Przeniesienie algorytmu UI do projektu hosta może zmienić zgodność instalacji i koszt aktualizacji. |

Źródła w AL — [architektura](../ARCHITECTURE.md), [deklaracje projektów](../../tools/r02/Release/projects.json), [obliczanie zgodności](../../tools/r02/Installation/compatibility.py), [widoczność hosta](../../src/Modules/AL.Modules.Core/AL.Modules.Core.csproj), [port zapisu prób](../../src/Features/AL.Discovery/Resume/ResumeAttemptStore.cs), [adapter SQLite](../../src/Features/AL.Workspaces/Persistence/Sqlite/ResumeSqliteStore.cs).

### Sprzężenie w Desktop

Po wykluczeniu `obj` i `bin` są 304 ręcznie utrzymywane pliki C# Desktop. Wcześniejszy wynik 310 obejmował sześć plików wygenerowanych. 54 części `TerminalWindow` zajmują 8464 wiersze. Zmierzyliśmy, co rzeczywiście łączy te pliki.

| Wariant Roslyn | Unikalne odwołania | Skierowane pary plików | Największa silnie spójna składowa |
|---|---:|---:|---:|
| Wszystkie części | 1212 | 474 | 53 z 54 |
| Tylko metody | 506 | 297 | 52 |
| Po odjęciu ośmiu nazw pędzli z poprzedniego badania | 1099 | 464 | 53 |
| Po odjęciu `controller`, `closing`, `tools`, `tabs`, `panes` | 1057 | 434 | 53 |

Składowa oznacza, że istnieją ścieżki od każdego pliku do każdego innego w grupie. Samo przeniesienie stylów lub zastąpienie pięciu pól wspólnym kontekstem zostawiłoby większość zależności. Odjęcie krawędzi to symulacja, efekt realnej refaktoryzacji wymaga ponownego pomiaru. `TerminalWindow.Failures.cs` jest jedyną częścią bez odwołań przychodzących z innych części w tym pomiarze. To nie przesądza o użyciu przez innych odbiorców.

935 z 1212 odwołań (77,1%) przekracza granicę pierwszego katalogu pod Desktop. Katalog jest przybliżeniem odpowiedzialności. Kolumny pokazują unikalne relacje do członków klasy w innych obszarach.

| Obszar | Części | Wychodzące | Przychodzące |
|---|---:|---:|---:|
| Sessions | 16 | 297 | 74 |
| Commands | 6 | 175 | 91 |
| Shell | 8 | 124 | 370 |
| Workspaces | 7 | 116 | 239 |
| Resources | 6 | 86 | 39 |
| Terminal | 2 | 43 | 76 |
| Dev | 5 | 38 | 1 |
| Settings | 1 | 34 | 27 |
| Connections | 2 | 11 | 15 |
| Extensions | 1 | 11 | 3 |

Z 297 odwołań wychodzących z Sessions aż 134 prowadzą do Shell, a 107 do Workspaces. Wydzielenie całego Sessions jako pierwszego projektu wymagałoby rozwiązania tych zależności. Opłaca się najpierw wyjąć z okna decyzje podejmowane na podstawie krótkich, niemutowalnych danych wejściowych. Wspólne pole `controller` i flaga `closing` występują każde w 43 innych częściach.

Drugi przebieg objął nazwy typów ze źródeł Desktop poza samym `TerminalWindow`. Otrzymaliśmy 907 różnych relacji plik → nazwa typu z innego obszaru, w tym diagnostykę. Najczęściej występują `SessionController` (79 plików spoza Sessions), `TerminalView` (42), `TerminalTheme` (38), `WorkspaceStyle` (31), `WorkspaceContext` (30), `WorkspaceButtonStyle` (29) i `WorkspaceIcon` (27). To wskazówki do przeglądu, nie liczba wywołań w czasie pracy. Warto rozdzielić trzy problemy.

1. W przypadku `SessionController` sprawdzić, czy konsument potrzebuje tożsamości, odczytu stanu, czy operacji na sesji. Zamiast przekazywać wszystkie uprawnienia, można przekazać wynik odczytu albo konkretną funkcję.
2. `TerminalView` skupia renderowanie i interakcję. Kod modelu powinien dostawać dane ekranu lub wynik zaznaczenia. Fokus, układ i obsługa klawiatury pozostają w adapterze Avalonia.
3. Style, ikony i semantyczne kolory to praktycznie wspólna warstwa UI. Wyodrębnienie ich ma sens jako uporządkowanie zależności. Samo przeniesienie nazw plików nie zmniejszy liczby konsumentów.

[Poprzednie badanie](REPO-ARCHITECTURE-RESEARCH.md) obejmowało 35 części i 802 relacje. Zmieniły się funkcje i mapa katalogów, dlatego różnica nie jest miarą regresji.

## 2. Czego rzeczywiście uczy ModuleApps

Poniższe ścieżki upstream są względem lokalnego `artifacts/dsModuleApps` na wskazanym wyżej commicie. Przykłady pokazują możliwości przypiętej wersji. Produkcyjne AL korzysta z Abstractions i własnego adaptera.

### Trzy znaczenia słowa Core

| Element | Gdzie należy | Kto może zależeć |
|---|---|---|
| Czyste reguły i modele dziedziny | Odpowiednia biblioteka funkcjonalna, np. AL.Workspaces | Dowolny uzasadniony konsument zachowujący kierunek zależności |
| `AL.Modules.Core` | Statyczna kompozycja AL, graf, start i zatrzymanie | Obecnie SessionHost i prototyp Runtime przez jawne uprawnienia |
| `platform/Core` i `platform/Hosting` | Silnik i hosting upstream | Kompozycja aplikacji. Wzorcowy moduł NeoWatch ma zakaz bezpośredniej zależności od tych projektów |

W NeoWatch plik `samples/NeoWatch/modules/Directory.Build.targets` pilnuje granic projektów. `platform/Analyzers/BoundaryAnalyzer.cs` sprawdza referencje do implementacji (MOD002) oraz brakujące deklaracje Require/Publish dla parametrów klientów i wydawców (MOD003). Analizator wyszukuje implementacje `IAppModule` i zbiera rejestracje w kompilacji. Przy wielu modułach w jednym zestawie taka suma deklaracji nie gwarantuje izolacji pojedynczej klasy. W produkcyjnym AL z `IModuleLifetime` potrzebne są własne testy. Dołączenie samego analizatora nie pokryje tego przypadku.

Oficjalny SDK zależy od Abstractions. Core dołącza SDK i Transport.InProcess, Hosting dodaje Core, ASP.NET Core i IPC. Testing korzysta z Core i SDK, Diagnostics z Hosting. To ma znaczenie także przy wyborze pojedynczego helpera. [Próba strict i AOT](../adr/SESSION-MODULE-HOST.md) zakończyła się błędami serializacji w dwóch pełniejszych wariantach. Zachować statyczne powiązania i `JsonTypeInfo` w aplikacji. Wrócić do decyzji po próbie nowej rewizji z tymi samymi kryteriami.

### Rozdzielić pięć pytań o zależności

| Graf | Pytanie | Kontrola |
|---|---|---|
| Kompilacja | Jakie implementacje i typy są widoczne? | ProjectReference, reguły warstw, odwołania do symboli |
| Żądania | Kto czeka na czyją odpowiedź? | Zgodność typu, wersji i dostawcy. Cykle oczekiwania, propagacja limitu czasu |
| Zdarzenia | Co można utracić, jak odtworzyć wynik? | Porządek, przeciążenie, numer sekwencji, odbudowa lub potwierdzenia |
| Cykl życia | Kto ma wystartować wcześniej i żyć dłużej? | `DependsOn`, `Requires`, `Provides`, odwrotne zatrzymanie, częściowy start |
| Wydanie | Które wejścia zmieniają zgodność działającego hosta? | Manifest R02, role host/protocol/frontend, test wymiany samego Desktop |

Przykład z CLI NeoWatch daje dziewięć krawędzi żądań i jedną zdarzenia. Dashboard pyta Catalog, a Catalog powiadamia Dashboard. Połączenie relacji dałoby pozorny cykl blokujący. `platform/Core/RequestGraph.cs` sprawdza wymagane żądania między modułami. `CallScope.cs` pilnuje ścieżki i terminu wykonania. Dla zdarzeń nadal trzeba wykluczyć pętlę niekończących się powiadomień.

W AL `al.session.control` zależy od `al.session.events`, gdyż odbiornik ma przeżyć ostatnie zamknięcie sesji. [ModuleGraph](../../src/Modules/AL.Modules.Core/ModuleGraph.cs) ustala kolejność również ze zdolności. Nie wstrzykuje klienta i nie dowodzi poprawności tras. [SessionModuleHost](../../src/Apps/AL.SessionHost/Hosting/SessionModuleHost.cs) tworzy katalog sesji i łączy obie części jawnie. [RuntimeFactory](../../src/Modules/AL.Runtime/Hosting/RuntimeFactory.cs) robi to samo dla innej pary Grid i Display.

### Wzorce wewnątrz modułu i wokół niego

| Mechanizm i źródło upstream | Przeniesienie do AL | Kiedy zatrzymać uogólnienie |
|---|---|---|
| Mały moduł w jednym pliku, `samples/Stockroom/Warehouse/WarehouseModule.cs` | Prosty właściciel usług może ograniczyć się do rejestracji operacji | Nie zakładać sześciu pustych katalogów ani wymuszonej klasy bazowej |
| Wspólny model i walidacja w `NeoWatch/contracts/Observations/Messages.cs` | Inwarianty zapisanego workspace i tożsamość linku przy odtwarzaniu | ID widoku, PID, epoka i generacja mają odrębne znaczenie |
| Dwa handlery nad wspólnym przebiegiem, `Catalog/Features/EnsureCoverage/Importer.cs` | Ręczne odświeżenie i odczyt okresowy mogą dzielić walidację, zegar i kontrolę odpowiedzi | Odczyt po zapisie wymaga świeżego potwierdzenia. Rozróżnić uprawnienia i zakres odpowiedzi |
| Rozdzielenie polityki i operacji, `CoveragePolicy` oraz `Importer` | Wybór kolejnej próbki oddzielić od I/O i od przepisywania pól UI | Algorytm nie powinien utrzymywać okna ani jego kontrolek |
| Adapter starszej wersji, `Ephemeris/Legacy.cs` | Stare kontrakty obsłużyć przez jawne mapowanie i ten sam przypadek użycia | Nowe uprawnienia lub inne skutki wymagają osobnej wersji |
| Pamięć podręczna z ponownym sprawdzeniem po oczekiwaniu, `Ephemeris/JplCache.cs` | Grupowanie równoległych odczytów tej samej sesji i rewizji po wykazaniu duplikacji | Nie łączyć zmian właściciela, zapisów ani zapytań z różnym zakresem danych |
| Granica błędów w `Catalog/Infrastructure/StorageBoundary.cs` | W adapterze przełożyć spodziewane błędy SQLite/IPC na wynik operacji | Zachować anulowanie, nieznany skutek, istniejące kody i kolejność odmów |
| Start i gotowość, `CatalogModule.cs`, `Core/HealthProbeRunner.cs` | Oddzielić poprawność tabeli tras od stanu połączenia, przeciążenia i wieku danych | Sam brak aktualnej próbki nie oznacza awarii procesu |
| Liczenie pracy po anulowaniu, `Core/DispatchGate.cs`, `WorkTracker.cs` | Test z opóźnioną operacją po rezygnacji klienta. Rozliczyć każde miejsce dokładnie raz | Koniec oczekiwania klienta nie gwarantuje końca operacji systemowej |
| Dziennik idempotencji, `SDK/CommandJournal.cs` | Porównać z rezerwacją próby wznowienia, statusem Unknown i uzgodnieniem w Discovery | Ponowienie startu procesu po utracie odpowiedzi może utworzyć drugi proces |
| Trwały outbox, `docs/outbox.md` i `Abstractions/RecipientPublisher.cs` | Dopiero gdy transakcja musi zagwarantować doręczenie konkretnemu odbiorcy po restarcie | Telemetria ma ograniczoną historię. Stan sesji można odbudować z migawki |
| Jawna zgoda na replikację, partycje i broadcast, `Abstractions/Execution.cs`, `Hosting/Ipc/ExecutionPlanner.cs` | W alokacji wyraźnie wskazać właściciela sesji, klucz kolejki i zakres danych | PTY, dzierżawa i kolejka zapisów wymagają autorytatywnego właściciela |
| Polityka restartu poza funkcją, `Hosting/Ipc/RestartPolicy.cs` | AL ma już `ExtensionRestartBackoff` z zegarem i kluczem zakresu | Reguła restartu workera różni się od ponownego połączenia z hostem |
| Manifest, zgodność i wycinek kontekstu, `Core/ManifestWriter.cs`, `Core/Compatibility.cs`, `tools/ModuleApps.Cli/context.py` | Generować widok operacja → publiczne zależności → testy z istniejących deklaracji | Nie utrzymywać równolegle kolejnego ręcznego katalogu tras do wykonania |
| Test modułu w izolacji, `Testing/ModuleTest.cs` | Podstawiony zegar, skrypt odpowiedzi, rejestr skutków i błędów odbiorcy | Wykorzystać obecne programy testowe AL. Koszt zależności Testing obejmuje też Core |

Ścieżki modułów Catalog i Ephemeris są względem `samples/NeoWatch/modules`. Wzorce pochodzą z analizy kodu, a nie z uruchomienia produkcyjnego hostingu ModuleApps.

## 3. Mapa współdzielenia w AL

### Wybór najmniejszej granicy

| Jeśli wspólne są… | Najmniejsza właściwa forma | Przykład |
|---|---|---|
| Ten sam typ danych i reguła | Metoda przy modelu albo czysta funkcja | Kolejność paneli, podział CPU |
| Znaczenie wyniku i prezentacja | Lokalny model odczytu, formatter lub widok | Ostatnia aktualna próbka, etykiety, ikony |
| Wiele wejść do tej samej operacji | Jeden koordynator z jawnymi danymi wejściowymi | Odczyt zasobów, uaktywnienie strony |
| Inwarianty przy różnych implementacjach | Wspólne przypadki testowe | Rozłączenie w trakcie zapisu, porzucenie rezerwacji |
| Wymiana danych między procesami lub niezależnie wersjonowanymi funkcjami | Kontrakt, wersja, mapowanie, zgodność | Sterowanie sesjami |
| Własny stan, niezależny start/stop, zasoby lub obsługa awarii | Moduł z właścicielem i jawną kompozycją | Odbiornik zdarzeń hosta |
| Potrzeba wymuszania granicy podczas kompilacji | Osobny projekt po sprawdzeniu zależności i publikacji | Dopiero gdy granicę da się wyrazić małym API |

### A. Dane i algorytmy

**Drzewo zapisanych paneli.** Trzy implementacje wykonują tę samą rekursję najpierw przez First, potem Second. Czwarta ma dodatkową gałąź zwracającą pusty wynik dla nierozpoznanego węzła. Jedna operacja w AL.Workspaces może przechodzić po poprawnym drzewie, zachowując kolejność i każde wystąpienie panelu. W dialogu trzeba jawnie rozstrzygnąć tolerowanie nieznanego węzła również wewnątrz poddrzewa. Deduplikacja należy do planera budżetu lub grupowania przyłączeń. Dwa panele jednej sesji są dwoma panelami i jednym odbiorcą części budżetu.

Źródła — [plan odtworzenia](../../src/Features/AL.Workspaces/Restore/WorkspaceRestorePlanner.cs), [mapper](../../src/Apps/AL.Desktop/Workspaces/Snapshots/PaneWorkspaceSnapshotMapper.cs), [okno paneli](../../src/Apps/AL.Desktop/Workspaces/Snapshots/PaneWorkspaceWindow.Snapshots.cs), [dialog](../../src/Apps/AL.Desktop/Workspaces/Snapshots/WorkspaceSnapshotDialog.cs).

**Budżet CPU.** [WorkspaceBudget](../../src/Features/AL.Workspaces/Persistence/Sqlite/WorkspaceBudgetStore.cs) jest obecnie zadeklarowany przy bazie. Model można umieścić obok reguł w `AL.Workspaces/Budgets`. Z [CpuBudgetPlanner](../../src/Apps/AL.Desktop/Resources/Budgets/CpuBudgetPlanner.cs) do domeny pasują wyłącznie udział, stabilne rozdzielenie reszty, najniższy pułap i przyczyna wyniku. Domyślne i maksymalne wartości przekazuje Desktop. Tytuły, formatowanie, odczyt sesji, zapis i kompensacja zostają u właściwych odbiorców. Obecna etykieta źródła progu jest tekstem dla użytkownika. Przy wydzielaniu zwrócić przyczynę i informację o ograniczeniu, a w adapterze odtworzyć etykietę. Sprawdzić także przypadek zbyt małego budżetu i ustawienie projektu. Nie przenosić tej reguły do AL.Resources tylko ze względu na nazwę. AL.Resources zajmuje się rezerwacją zasobów hosta.

**Tożsamość.** Podobieństwo pól kilku rekordów jest mylące.

| Dane | Do czego wystarczają | Co traci uproszczenie do samego ID |
|---|---|---|
| `WorkspaceSessionLink` | Związanie zapisanej sesji z generacją właściciela | Odróżnienie starego hosta |
| `TabCpuTarget` | Historia pomiarów konkretnego uruchomienia | Rozdzielenie kolejnych uruchomień przez czas startu |
| `SessionTarget` | ID, epoka i aktywacja u aktualnego kontrolera | Odwołanie prawa do sterowania po przełączeniu |
| `ResourceTarget` | Generacja, widok, sesja, epoka, stan końca, piszący, rewizja | Odrzucenie spóźnionego wyniku odczytu lub edycji |

Kierunek bezpiecznego współdzielenia to jawne projekcje z dokładniejszych danych do węższego klucza. Zachować kontrolę po każdym istotnym oczekiwaniu. [ResourceViewState](../../src/Apps/AL.Desktop/Resources/Monitoring/ResourceViewState.cs), [SessionTarget](../../src/Apps/AL.Desktop/Sessions/SessionTarget.cs), [WorkspaceSnapshot](../../src/Features/AL.Workspaces/Snapshots/WorkspaceSnapshot.cs).

### B. Monitoring jako pilotaż modułu funkcjonalnego

Dzisiejsze okno ma własny timer i historię. Aktywne, widoczne okno z zamkniętymi narzędziami pobiera cele ze wszystkich widocznych okien. Odfiltrowuje zajętych właścicieli, deduplikuje klucze i odczytuje sekwencyjnie do ośmiu celów na sekundę z budżetem 850 ms na rundę. Zapisuje do własnego `TabCpuSampler`. Po zmianie fokusu dwie historie mogą zawierać różne odcinki czasu. Podsumowanie inspektora łączy ostatnie odczyty z okien danego workspace. Nagłówek i historia przypiętego panelu korzystają z lokalnego bufora.

Osobną ścieżkę ma [ResourcePresenter](../../src/Apps/AL.Desktop/Resources/Monitoring/ResourcePresenter.cs). Strona zasobów i inspektor potrafią współdzielić wynik, powtórzyć go drugiemu widokowi i zachować edycję. [ResourceSampleCoordinator](../../src/Apps/AL.Desktop/Resources/Monitoring/ResourceSampleCoordinator.cs) już odpowiada za aktualność szczegółowego odczytu. Nazwa kolejnego koordynatora powinna wskazywać konkretnie próbkowanie historii wielu terminali.

```mermaid
flowchart LR
    W[Okna i aktywne panele] -->|migawka celów| P[Plan rundy]
    P -->|klucz i kolejność| R[Odczyt z limitem czasu]
    R -->|weryfikacja generacji i startu| H[Historia terminala]
    H --> V[Nagłówek, stopka i wykres]
    H --> A[Agregaty zakładek i workspace]
    S[Wybór i rewizja edycji] --> D[ResourcePresenter]
    D --> I[Inspektor i strona]
    L[Zapis limitu] -->|potwierdzenie lub nowy odczyt| D
```

**Etap pierwszy.** Okno przygotowuje migawkę celów i odświeża widok. Wydzielić czysty wybór kolejnej partii i sprawdzanie odpowiedzi. Zachować tożsamość właściciela, anulowanie, pozycję rotacji i ograniczenie jednej rundy. Test musi uwzględnić przerwanie partii w połowie. Przesunięcie kursora z góry o osiem pomijałoby nieobsłużone cele. Istniejący sampler już przechowuje bufor do pięciu minut i 301 próbek. Osobny obiekt historii byłby uzasadniony po zmianie jej czasu życia.

**Etap drugi.** Zmierzyć przełączenie A → B → A z dwoma widokami tej samej sesji i dwa odrębne workspace. Policzyć faktyczne odczyty, czas od ostatniej próbki, odrzucone spóźnione odpowiedzi, przerwy i trzymane po zamknięciu kontrolery. Dopiero gdy lokalna historia gubi ciągłość wymaganą przez produkt, wypróbować wspólną historię dla procesu Desktop z wpisami według `TabCpuTarget`. Okna subskrybują interesujące klucze. Po zniknięciu ostatniego odbiorcy wpis podlega ograniczonej retencji. Zamknięcie jednego okna nie może usuwać próbek nadal używanych przez inne. Prawo do zapisu pozostaje przy aktualnym kontrolerze.

| Reguła | Obecna wartość | Decyzja |
|---|---:|---|
| Świeżość bieżącego odczytu | ≤ 3 s | Wspólna funkcja dla nagłówka, stopki i historii z podanym czasem `now` |
| Ciągłość miniwykresu i dużego wykresu | ≤ 2,5 s oraz ≤ 3 s | Osobna decyzja o przerwach. Miniwykres kończy okno na ostatniej próbce, historia na czasie odświeżenia |
| Obliczanie delty CPU | 250 ms do 10 s | Reguła w CpuUsage |
| Ważność agregatu zakładki | ≤ 10 s | Oddzielna reguła od okna delty CPU |

Osiem dostępnych sesji na hosta mieści się w idealnej rundzie. Wystarczy jednak jeden wolny kanał, zmiana fokusu lub pominięcie zajętego kontrolera, aby próbkowanie się opóźniło. 24 i 32 unikalne cele w symulacji dawałyby nominalnie 3 i 4 s na obrót. To wyłącznie syntetyczny scenariusz skalowania. Liczba paneli nie odpowiada liczbie sesji. Dla realnego testu wybrać 1, 4 i 8 sesji, kilka widoków jednej sesji, przerwanie po drugim odczycie, zmianę właściciela i zamknięcie okna w locie. Dopiero dodatkowe pomiary mogą uzasadnić zmianę limitów.

Źródła — [pętla](../../src/Apps/AL.Desktop/Resources/Monitoring/TerminalWindow.TabCpu.cs), [agregaty](../../src/Apps/AL.Desktop/Resources/Monitoring/TerminalWindow.Resources.cs), [lokalne odświeżanie](../../src/Apps/AL.Desktop/Settings/TerminalWindow.Settings.cs), [bufor](../../src/Apps/AL.Desktop/Resources/Monitoring/TabCpuSampler.cs), [limit hosta](../../src/Apps/AL.SessionHost/Policies/SessionDomainPolicy.cs).

### C. UI, polecenia i praca asynchroniczna

1. **Wspólne elementy UI.** Pięć plików spoza Resources używa `ResourceDisplay` — widoki katalogu, miniatury, układów, archiwum i inspektora. [ActionButton](../../src/Apps/AL.Desktop/Resources/Monitoring/ResourceDisplay.cs) jedynie zmienia kolejność parametrów `WorkspaceButtonStyle.CreateOutline`. Usunąć zbędny krok, a wspólne etykiety, obramowania i nagłówki umieścić przy istniejących stylach po porównaniu zachowania. W przeciwnym kierunku nagłówek zasobów zależy od `FooterSparkline`. Po dwóch realnych konsumentach sensowna jest nazwa `ResourceSparkline` we wspólnej części prezentacji monitoringu.
2. **Rejestr stron.** [TerminalWindow.Tools](../../src/Apps/AL.Desktop/Shell/TerminalWindow.Tools.cs) rejestruje sześć stron, po czym ręcznie odróżnia cztery przy odświeżaniu. [WorkspaceToolHost](../../src/Apps/AL.Desktop/Shell/WorkspaceToolHost.cs) ma asynchroniczną decyzję wyjścia, lecz `Open` zwraca void. `OpenSettingsAsync` od razu zwraca ukończone zadanie. Gdy pojawi się kolejna strona z opóźnioną decyzją wyjścia, nawigacja do konkretnego pola może nastąpić za wcześnie. Zaproponować `Task<bool> OpenAsync(string id)` oraz rejestrację widoku wraz z zachowaniem przy wejściu. Czekać na wybór strony, a następnie ustawiać fokus. Testować odmowę, dwukrotne kliknięcie i zamknięcie.
3. **Dostawcy poleceń.** Rozwinąć istniejące HostPalette, WorkspacePalette i SelectionPalette o wpisy konkretnych funkcji. [PaletteState](../../src/Apps/AL.Desktop/Commands/PaletteState.cs) wykonuje `DistinctBy(Identity)`. Sprawdzić kolizje przed deduplikacją, używając pełnego klucza operacja, cel i wariant. Jawnie obsłużyć celowe aliasy. Stabilne ID jest szczególnie ważne dla [SettingsFieldCatalog](../../src/Apps/AL.Desktop/Settings/SettingsFieldCatalog.cs). AL.Commands ma inną rolę — język, walidację, plan i wykonanie. Da się mapować wybrane działania palety na te same operacje bez przepuszczania każdego gestu UI przez parser.
4. **Spóźnione odczyty.** Katalog workspace i układy czytają SQLite w widoku. Wzorem [HostListPresenter](../../src/Apps/AL.Desktop/Sessions/Hosts/HostListPresenter.cs) wydzielić lokalny stan listy i podglądu z podstawialnym odczytem. Katalog współdzieli wersję listy i podglądu, układy mają odrębne wersje. Najpierw wspólne testy zmiany wyboru, odwrotnej kolejności, błędu i zamknięcia. Dopiero zgodność reguł pozwala wydzielić wspólny mechanizm.
5. **Diagnostyka.** W pomiarze typów wejściami do Dev były uruchomienie StressRunner z Program, `DevMode.Matches` w rankingu i `ChaosFault` w SessionController. Punkt startowy procesu to naturalne miejsce wyboru trybu. Wyszukiwanie ukrytych poleceń można wyrazić lokalną regułą dopasowania, a symulację awarii ograniczyć do granicy odczytu. Zachować dokładne kody i domyślnie bezczynne zachowanie. Testowanie przez publiczne operacje powinno mieć pierwszeństwo przed wystawianiem wnętrza kontrolera.

### D. Host, sesje, rozszerzenia i obsługa awarii

**Kontrakt operacji.** Dla bieżących źródeł zbiory nazw 16 atrybutów Operation v1 oraz nazw w Bind są zgodne. Wszystkie 16 konkretnych par żądanie–odpowiedź w Bind ma odpowiednik w IClient i IHandler. Test sprawdza metadane żądań. Liczba 15 w [komunikacie testowym](../../tests/Unit/Apps/AL.SessionHost.Tests/SessionEventChecks.cs) jest nieaktualna. Historyczne wyniki M4 opisują wcześniejszą wersję i powinny zachować swoje liczby.

| Grupa | Nazwy na łączu | Wymaga sesji w tabeli |
|---|---|---|
| Katalog i tworzenie | list, create, create.domain, create.folder, create.cli, create.ssh, create.extension | Nie |
| Przyłączenie i własność | attach, take, claim, detach, close | Tak |
| Zasoby | resources, resources.cpu, domains.limit | Tak |
| Lista domen | domains | Nie |

Sama liczba i unikalność nie wykryją zamiany flagi wymagania sesji. W teście porównać jawny zatwierdzony zestaw nazw, wersji, typów, odpowiedzi i flag z aktualnymi deklaracjami. Sprawdzić również usunięcie operacji, zmianę flagi przy stałej liczbie, zmianę typu oraz błędy polityki. W teście klienta dodać wzorcowe ramki dla `ssh.capabilities` i `create.ssh`, w tym odmowę starszego hosta bez wysyłania tworzenia. [Test SSH z rzeczywistym połączeniem](../../tests/Integration/Sessions/AL.SessionProbe/SshLoopbackChecks.cs) i test uruchomienia u hosta pokrywają inne warstwy.

Granice kontroli są istotne. [CommandPolicy](../../src/Apps/AL.SessionHost/Policies/CommandPolicy.cs) dopuszcza na kanale danych tylko read, follow i ich warianty SSH. Write i resize korzystają z kanału sterowania poza tabelą 16 tras. Dodatkowe operacje możliwości, rozszerzeń i historii też wymagają własnego pokrycia. Nie uzależniać liczby wszystkich operacji protokołu od liczby Bind. Zachować kontrolę połączenia, członkostwa i piszącego pod właściwą blokadą. [SessionControlRoute](../../src/Apps/AL.SessionHost/Sessions/SessionControlRoute.cs), [SessionRoutes](../../src/Apps/AL.SessionHost/Hosting/SessionRoutes.cs), [SessionDirectory](../../src/Apps/AL.SessionHost/Sessions/SessionDirectory.cs), [test ramek klienta](../../tests/Unit/Sessions/AL.Session.Client.Tests/ControlCompatibilityChecks.cs).

**Dwa niewielkie uproszczenia.**

- [CloseSession](../../src/Apps/AL.SessionHost/Sessions/OwnedSession.Control.cs) może użyć istniejącego [RequireWriter](../../src/Apps/AL.SessionHost/Sessions/OwnedSession.Resources.cs) wewnątrz UnderGateAsync. Zachować sprawdzenie członkostwa, kolejność błędów i asynchroniczne zakończenie sesji. Nie zwalniać blokady między weryfikacją i skutkiem.
- [Uruchomienie dostawcy](../../src/Apps/AL.SessionHost/Extensions/SessionDirectory.ExtensionProviders.cs) i [uruchomienie workera](../../src/Apps/AL.SessionHost/Extensions/ExtensionWorkers.cs) współdzielą porównanie dwóch skrótów pakietu oraz kontrolę identyczności zbioru zgód i braku duplikatów. Wydzielić tylko predykaty. Zachować dokładny wymagany grant dostawcy, tryb placement, zakres dzierżawy pakietu przez start, mapowanie błędów i politykę ponowień. Testy obejmują zmianę pakietu, brakującą i nadmiarową zgodę, duplikat i awarię startu.

**Gwarancje, które warto współdzielić przez testy.**

| Przepływ | Gwarancja | Próba awarii |
|---|---|---|
| PendingSession i uruchomienie workera | Publikacja po sukcesie, zwolnienie nieprzejętego zasobu dokładnie raz | Błąd po uruchomieniu, anulowanie, kolizja ID, awaria Dispose |
| WorkspaceSaveQueue | FIFO dla jednego workspace w procesie, niezależne pozostałe kolejki | Pierwszy zapis zawodzi, drugi ma się wykonać. Osobno zbadać drugi proces |
| SessionEventDispatcher | Odbudowa z migawki po utracie zdarzenia | Przepełnienie ostatnim zdarzeniem i błąd subskrybenta. Oddzielny kanał powiadomienia musi uruchomić odbudowę |
| CpuBudgetApplication | Obniżenia przed podwyżkami, cofanie w odwrotnej kolejności z kontrolą rewizji | Utrata odpowiedzi po zapisie, ręczna zmiana wartości, utrata piszącego |
| ResumeCoordinator | Rezerwacja próby i uzgodnienie nieznanego wyniku | Awaria po starcie przed zapisem wyniku. Nie ponawiać w ciemno |
| ModuleHost | Zatrzymanie w odwrotnej kolejności, także po częściowym starcie | Anulowanie ostatniego startu i wyjątek w jednym z zatrzymań |

[SessionEventDispatcher](../../src/Apps/AL.SessionHost/Hosting/SessionEventDispatcher.cs) ma inne gwarancje niż oczekujący na odbiorcę `LocalPublisher` z AL.Runtime. [WorkspaceSaveQueue](../../src/Apps/AL.Desktop/Workspaces/Snapshots/WorkspaceSaveQueue.cs), [CpuBudgetApplication](../../src/Apps/AL.Desktop/Resources/Budgets/CpuBudgetApplication.cs) i [ResumeCoordinator](../../src/Features/AL.Discovery/Resume/ResumeCoordinator.cs) pokazują trzy odrębne odpowiedzi na awarię. Generyczna kolejka z retry naruszyłaby część tych gwarancji.

## 4. Kolejność wdrażania i kryteria decyzji

| Kolejność | Niezależny zakres zmiany | Warunek przyjęcia |
|---|---|---|
| 0 | Rozszerzyć testy tras i walidator warstw. Weryfikować zakazane referencje na przykładach pozytywnych i negatywnych | Kontrolowana zamiana flagi, brak klienta, zakazane Features → Sessions i Desktop → Transport są wykrywane. Dozwolone Workspaces → Discovery przechodzi |
| 1A | Wydzielić przejście po migawce w Workspaces | Porządek, powtórzona sesja, niezwiązany panel, aktywny panel i jawna obsługa nieznanego typu. WorkspaceAttachChecks, WorkspaceLayoutChecks, ScreenMoveCoordinatorChecks, BudgetChecks |
| 1B | Usunąć zależność pięciu widoków od pomocniczych metod ResourceDisplay | Zachowane nazwy automatyzacji, układ, kolory oraz dostępność przy DPI. Ponowić DesktopDpi |
| 1C | Dwa uproszczenia hosta jako osobne zmiany | Testy uprawnień, uruchomienia, dzierżaw, synchronizacji i regresja klient–host |
| 2 | Czysty planer budżetów po 1A | Dla tych samych wejść identyczne przydziały, komunikaty i etykiety, brak AL.Session.Contracts w Workspaces |
| 3 | Pilot monitoringu po pomiarze bazowym | Testy bez okna dla planu rundy i świeżości, przełączenie okien, spóźniona odpowiedź, stabilna liczba odczytów, zamknięcie i brak wycieku |
| 4 | Strony, polecenia i lokalne prezentery | Opóźniona odmowa wyjścia, poprawny fokus i anulowanie, brak przypadkowych kolizji przed DistinctBy, cofnięcie uprawnień przed wykonaniem |
| 5 | Ocenić, czy któryś obszar zasługuje na osobny projekt | Wąskie API, jednoznaczny właściciel, brak cykli po uwzględnieniu adapterów, znana rola R02, pomyślna publikacja Native AOT i wymiana UI z żywą sesją |

Etapy 1A–1C można prowadzić równolegle. Każdy ma osobny test i możliwość cofnięcia. Przed przenosinami warto sprawdzić, czy drugi klient korzysta z dokładnie tej samej reguły i co konkretnie może zmienić się niezależnie. Granice dla jednego odbiorcy mają sens, jeśli chronią proces, wersjonowanie, nieodwracalną operację lub zasób z własnym czasem życia.

Po każdym etapie porównać graf części okna oraz graf nowych typów. Jeżeli liczba odwołań maleje tylko dlatego, że nowa klasa przyjmuje całe okno, efekt jest pozorny. Dla kosztu działania porównać dwa przebiegi tej samej wersji przed oceną zmian, zebrać liczbę wywołań, rozkład czasu odczytu i alokacje. Mierzyć osobno wersję zarządzaną i opublikowaną. [Doświadczenia z poprzedniego pomiaru](../evidence/IT-0011B/ModuleApps/M5/results.md).

### Jak organizować kolejne funkcje

W małej funkcji wystarczy klasa i test. W większej wygodnym punktem startowym jest plik rejestracji, katalogi przypadków użycia z lokalnymi typami i testy kontraktu. Dane wspólne wynosić do modelu dopiero przy drugim zastosowaniu. Port deklaruje odbiorca, adapter pozostaje przy technice dostępu, a kompozycja dobiera konkretne implementacje. W module z UI właściciel okna kontroluje dyspozytor, fokus i odpięcie widoków. W module z procesem właściciel rezerwacji odpowiada za przejęcie i zwolnienie.

Dla kolejnych agentów przydatny będzie automatycznie składany opis funkcji. Powinien zawierać operacje wejściowe, jawne zależności, dane posiadane i pożyczone, warunek aktualności, skutki awarii, testy i punkt kompozycji. Wykorzystać istniejące deklaracje, CodeGraph i mechanizm walidacji wydania. Generowanie kolejnego niezależnego pliku konfiguracji wykonawczej grozi rozjazdem z kodem.

## 5. Metoda, powtarzalność i ograniczenia

- Początek analizy obejmował `f87a54e` i 15 lokalnych plików dotyczących wykresów. W toku pracy HEAD przeszedł do `f7bdb60` z tym samym zestawem ścieżek. Ponowne wyznaczenie grafu części okna dało identyczny CSV. Indeks CodeGraph zgłaszał aktualność. Rewizja zewnętrzna była zgodna z przypięciem R02.
- Użyto [istniejącego analizatora Roslyn](../evidence/REPO-ARCHITECTURE/partial-coupling.cs) w kopii roboczej poza repozytorium. Ustawiono źródła na `src/Apps/AL.Desktop`, podano katalog bin i GlobalUsings z Release win-x64. Krawędź to unikalny zestaw plik odwołania, plik definicji, rodzaj i nazwa członka. Dla każdej pary wyznaczono osiągalność w obu kierunkach. Porównanie pędzli wykorzystuje osiem nazw z [poprzedniego skryptu](../evidence/REPO-ARCHITECTURE/summarize.py). Analizator sprawdził diagnostykę części okna. Pomiar nazw typów opiera się na rozwiązanych SimpleNameSyntax i pierwszej deklaracji typu, z wykluczeniem TerminalWindow. To oszacowanie, które może pomijać użycia pośrednie lub zlewać identyczne krótkie nazwy.
- Przeszukano również wspólne ciągi sześciu wierszy C# w `src` z wyłączeniem bin, obj, pustych i krótkich wierszy do trzech znaków, nagłówków using, namespace i komentarzy liniowych. 13 par plików miało co najmniej jedno takie dopasowanie. Najdłuższe serie dotyczyły prób uruchomieniowych i konfiguracji okien dialogowych. Takie wyszukiwanie pomija podobne mechanizmy z różnymi nazwami, dlatego najważniejsze wnioski wynikają z analizy odpowiedzialności i przebiegów.
- Porównanie zbiorów deklaracji w źródłach jest kontrolą statyczną. Generyczne `IHandler<Q,T>` z definicji Bind wyłączono z par konkretnych. Zgodność faktycznych ramek wymaga testów na łączu.
- CLI ModuleApps zweryfikowało dostarczone manifesty NeoWatch (5 modułów, 9 udostępnianych operacji wraz ze zdarzeniem) i Stockroom (2 moduły, 1 operacja). Oba wyniki 0. Użyto także `graph --format text` dla NeoWatch. Manifesty pochodzą z checkoutu. Nie eksportowano ich ponownie.
- AL.Desktop Release win-x64 zbudowano bez ostrzeżeń i błędów. Programy Release AL.Composition.Tests, AL.SessionHost.Tests, AL.Session.Client.Tests, AL.Workspaces.Tests i AL.Desktop.Tests zakończyły się kodem 0. Pierwsze uruchomienie zestawu hosta wymagało uzupełnienia CorePath. Powtórzenie użyło biblioteki zgodnej z przypiętym SHA-256 w [publish.py](../../tools/r02/publish.py). Kontrola projektu `verify_solution` przeszła.
- Iteracja obejmuje pomiary statyczne i wybrane testy zarządzane. Nie obejmuje nowej publikacji AOT, pełnego testu UI, testu pod obciążeniem ani pomiarów dwóch rzeczywistych okien. Wnioski o wydajności i zachowaniu przy przełączeniu fokusu wyznaczają eksperymenty, a nie potwierdzone regresje. Raport nie wprowadza zmian do działania produktu.
