# AL × ModuleApps · sterowanie terminalami

Plan wykonawczy po IT-0011B, 19.12.2026. **Wdrożenie robocze M1–M4.** [Wyniki M0–M5, odstępstwa i decyzja o wydaniu](../evidence/IT-0011B/ModuleApps/results.md) · [ADR hostingu](../adr/SESSION-MODULE-HOST.md). Poniżej zachowano oryginalny plan, w tym progi sprzed pomiaru. Punktem odniesienia jest [AL 8678193](https://github.com/clickbytes/AL/commit/8678193129d1c15c2e33afbd38afa51c73cd29f0) z [SoftwareGraph ddb78ee](https://github.com/clickbytes/SoftwareGraph/commit/ddb78eeeb21b3460359b0b11699df275a348e02e) oraz ModuleApps 0.3.0 `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`. [Wyniki sprzed tej migracji](../evidence/IT-0011B/refactor.md) · [Decyzja R02](../adr/R02.md) · [Walidacja](../VALIDATION.md).

**Cel.** Jeden sposób definiowania, rejestrowania i wywoływania operacji sterujących. Tożsamość klienta, życie powłoki i decyzja o zapisie pozostają po stronie AL.SessionHost. Desktop korzysta z typowanych klientów. AL.Runtime pozostaje osobnym programem testującym moduły i broker. Nie uruchamiamy drugiego właściciela tej samej sesji.

## Graf i kolejność

```mermaid
flowchart TD
    B["M0 · zamroź bazę, przypadki v1 i pomiary A"]
    C1["M1a · pięć typów startu i klient"]
    C2["M1b · rezerwacja, uruchomienie i wycofanie"]
    C3["M1c · podłącz routing i sprawdź wyścigi"]
    R1["M2a · odczyt zasobów i limit CPU"]
    R2["M2b · domeny i budżety Desktop"]
    E1["M3a · zdarzenia hosta i kolejność"]
    E2["M3b · przeciążenie, utrata i odbudowa"]
    H0["M4a · izolowana próba Core i Hosting 0.3.0"]
    H1["M4b · wspólny skład modułów, trasy i zamykanie"]
    V{"M5 · poprawność, AOT i porównanie A/B"}
    B --> C1 & C2 & H0
    C1 & C2 --> C3
    C3 --> R1 --> R2
    C3 --> E1
    R1 & E1 --> E2
    R2 & E2 & H0 --> H1 --> V
    V -->|zaliczone| D["ADR, wynik i punkt wznowienia"]
    V -->|regresja| F["Wróć do ostatniej zaliczonej trasy i powtórz próbę"]
```

Każdy węzeł to osobny przydział. Prowadzący integruje, sprawdza kod drugiej osoby i podpisuje wynik. Przydziela maksymalnie trzy niezależne prace naraz. Nie przydziela równolegle zmian tych samych plików. Przy integracji wyłącznie prowadzący zmienia `SessionDirectory.cs`, `SessionControlRoute.cs`, `Program.cs`, mapę publikacji, pliki projektów i punkt wznowienia. Zadania M2 i M3 po M1 mogą działać w osobnych plikach. Próby wydajności prowadzić bez równoległych kompilacji.

| Kolejność | Wykonawca 1 | Wykonawca 2 | Wykonawca 3 | Prowadzący |
|---|---|---|---|---|
| M0 | przypadki zgodności v1 | kontrolowane błędy providera | narzędzie pomiarowe | sprawdzenie prób i pomiar A |
| M1 | M1a | M1b | M4a tylko w izolacji | M1c i porównanie z bazą |
| M2–M3 | M2a, potem M2b | M3a, potem M3b | testy wyścigów dwóch klientów | integracja zdarzeń CPU, przegląd i regresja |
| M4 | rejestr tras | uruchomienie i zatrzymanie | audyt źródeł i zgodności AOT | wybór wariantu oraz podłączenie obu aplikacji |
| M5 | analiza śladów po pomiarze | niezależne przeliczenie | przegląd skutków migracji | pomiar B, decyzja i publikacja dokumentacji |

### Granice i kotwice

Ścieżki skrócone w tabelach są względne wobec katalogów poniżej. Znak **+** oznacza proponowany nowy plik. Pozostałe wskazują istniejące wejścia. W CodeGraph wybieraj wyniki zaczynające się od `src/` i `tests/`. Lokalny klon `AL/src/` może mieć starsze symbole.

| Skrót | Katalog | Punkt wejścia |
|---|---|---|
| H | `src/Apps/AL.SessionHost` | `Program.Main → Hosting/ClientRegistry.ExchangeAsync → Sessions/SessionDirectory.HandleAsync` |
| C | `src/Sessions/AL.Session.Contracts` | `Control/SessionOperations.cs`, `Protocol/TerminalResourceSnapshot.cs` |
| L | `src/Sessions/AL.Session.Client` | `SessionClient.cs`, `SessionClient.Control.cs`, `Lane.cs` |
| D | `src/Apps/AL.Desktop` | `Sessions/Connection.cs`, `Sessions/SessionController.cs` |
| R | `src/Features/AL.Resources` | `ResourceAdmission.cs` |
| T | `src/Terminal/AL.Terminal` | `Windows/Jobs/WindowsJobResources.cs` |
| M | `src/Modules` | `AL.Modules.Core/ModuleHost.cs`, `AL.Runtime/Hosting/RuntimeFactory.cs` |
| U | `tests/Unit` | `Apps/AL.SessionHost.Tests`, `Sessions/AL.Session.Client.Tests`, `Apps/AL.Desktop.Tests` |
| I | `tests/Integration` | `Sessions/AL.SessionProbe`, `Sessions/DomainLoad`, `WindowRecovery` |

- Produktowa sesja zawiera ekrany i panele. `SessionId` protokołu identyfikuje konkretny terminal. Dwa widoki tego samego terminala zużywają jedną rezerwację. Budżet ekranu obejmuje zbiór unikalnych procesów objętych planem.
- Obecne trasy list, attach, claim, take, detach i close są wzorcem. `ClientRegistry` sprawdza sekwencję, klienta i generację. `CommandPolicy.Check` sprawdza operację, kanał i kształt. Handler sprawdza dynamiczne uprawnienia pod blokadą sesji. Kontrakty nie przyjmują deklaracji tożsamości, członkostwa ani prawa zapisu.
- Bez zmian w formacie v1, kolejności odpowiedzi, kanale PTY, read, follow, write i resize. Komenda ma jedną ścieżkę wykonania. Nigdy nie wykonuj starej i nowej mutacji na tym samym procesie. Porównania wykonuj na dwóch prywatnych instancjach.
- Zachowaj istniejące limity czasu. `Lane` ma budżet 15 s, limit wysłania odpowiedzi hosta wynosi 5 s. Po częściowej wymianie wynik może być nieznany. Zamknij uszkodzony kanał i po ponownym połączeniu uzgodnij stan. Bez automatycznego ponowienia startu, zmiany limitu czy zamknięcia.

## M0 · baza przed zmianą kodu

1. Przygotuj oddzielną kopię rewizji A i przypięte zależności zgodnie z [README](../../README.md#build-from-source). Zapisz SDK, RID, wersję Windows, sprzęt, zasilanie, konfigurację CPU, manifesty, identyfikatory źródeł i pakietów. Zachowaj zaufaną kopię `tools/r02` z A. Nie używaj domyślnej sesji użytkownika.
2. Przygotuj **+** `tools/r02/Measurements/moduleapps.py` i testy czytające surowe próbki. Ten sam zewnętrzny program pomiarowy i identyczny scenariusz mają obsłużyć A i B. Najpierw wykonaj serię kontrolną A/A z sekcji M5 i zamroź metodę. Brak stabilnej bazy blokuje decyzję o wydajności.
3. Utrwal macierz żądań w **+** `U/Sessions/AL.Session.Client.Tests/ControlCompatibilityChecks.cs`. Dla każdego przypadku zapisz op, kanał, wartości opcjonalne, rodzaj odpowiedzi i dokładny kod odmowy. Normalizuj tylko zmienne identyfikatory i zegary. Wzorzec to `ControlClientChecks.cs`.
4. Rozszerz `U/Apps/AL.SessionHost.Tests/FakeProvider.cs` o bariery startu i liczniki startów, zapisów limitu oraz Dispose. Steruj wyścigami przez sygnały, bez arbitralnych opóźnień. Nowe zestawy wywołuj jawnie z odpowiedniego testowego `Program.cs`.

**Odbiór M0.** Baza uruchamia się z czystej kopii, przechodzi macierz v1 i standardową regresję. Prowadzący zapisuje oczekiwane wyniki, budżety i skróty narzędzi przed pierwszą zmianą funkcjonalną. Dotychczasowe 47 par R01 nie mierzy narzutu produkcyjnego SessionHost.

## M1 · tworzenie i rezerwacje

### M1a · kontrakty oraz klient

**+** `C/Control/SessionCreation.cs`. Pięć zamkniętych rekordów `ICommand<SessionInfo>` z osobnymi identyfikatorami Operation w wersji 1. Każdy przekazuje kolumny i wiersze. Zachowaj wymagane i opcjonalne pola v1 bez uniwersalnego worka parametrów.

| Metoda L/SessionClient.cs | Rekord i operacja modułu | v1 | Pozostałe dane |
|---|---|---|---|
| CreateAsync | CreateShell · al.session.create | create | profil powłoki |
| CreateInDomainAsync | CreateDomainShell · al.session.create.domain | create.domain | profil i domena |
| CreateInFolderAsync | CreateFolderShell · al.session.create.folder | create.folder | profil, katalog i opcjonalna domena |
| CreateCliAsync | CreateCliSession · al.session.create.cli | create.cli | CliLaunchRequest i opcjonalna domena |
| CreateExtensionSessionAsync | CreateProviderSession · al.session.create.extension | create.extension | ExtensionControl i opcjonalna domena. Zachowaj SupportsExtensionProvidersAsync oraz CheckExtensionCreate |

**+** `L/SessionClient.Creation.cs` implementuje pięć IClient i mapuje żądania na bieżący control lane. Dotychczasowe metody delegują do SendAsync. W `D/Sessions/Connection.cs` wybieraj typowany wariant bez zmiany przepływu UI. Porównaj serializację, brakujące odpowiedzi, odmowy i obsługę starego klienta. Nie loguj argumentów CLI, katalogów ani treści zgód.

### M1b · własność zasobów

| Plik | Zakres pracy |
|---|---|
| **+** H/Sessions/SessionCreationHandler.cs | Handlery startu, wspólna sekwencja i mapowanie błędów znanych z SessionDirectory.CreateAsync. Tożsamość klienta pochodzi z hosta. |
| **+** H/Sessions/PendingSession.cs | Jeden właściciel ReservationToken i nieopublikowanego ITerminalSession. Przekazanie do katalogu kończy odpowiedzialność obiektu tymczasowego. DisposeAsync jest bezpieczne przy drugim wywołaniu. |
| H/Extensions/SessionDirectory.ExtensionProviders.cs i H/Policies/CliLaunchPolicy.cs | Zachowaj ponowną weryfikację plików, skrótów, uprawnień, możliwości i czas życia uchwytu zatwierdzonego programu. Nie zastępuj jej flagą z UI. |
| H/Policies/SessionDomainPolicy.cs i R/ResourceAdmission.cs | Zachowaj TryReserve, Release, Snapshot oraz wspólny budżet. Nie dodawaj drugiego licznika. |
| H/Sessions/SessionDirectory.cs | Katalog przejmuje terminal i token atomowo przez TryAdd. RemoveAsync przez TryRemove wybiera jednego sprzątającego. Zachowaj EndAsync oraz Release w finally. |

```mermaid
flowchart LR
    A["Walidacja i katalog roboczy"] --> B{"TryReserve"}
    B -->|odmowa| X["session_limit, zero startów"]
    B -->|token| C["Zweryfikuj źródło i uruchom"]
    C --> D{"TryAdd"}
    C -->|błąd lub anulowanie przed publikacją| F["Dispose terminala, potem Release w finally"]
    D -->|kolizja| F
    D -->|sukces| E["Katalog posiada terminal i token"]
    E --> G["Close, exit, drain failure lub stop hosta"]
    G --> H["TryRemove → EndAsync → Release"]
```

### M1c · integracja i odbiór

Prowadzący podpina w `H/Sessions/SessionControlRoute.cs` trasy operujące na katalogu przed wyszukaniem konkretnego SessionId. Zachowuje walidację, dostępność funkcji i znaczenie błędów. W czasie startu nie trzymaj globalnej blokady wokół wywołania providera. Ustal deterministyczny punkt publikacji. Po udanym TryAdd utrata odpowiedzi nie może zwolnić rezerwacji żywej powłoki.

**+** `U/Apps/AL.SessionHost.Tests/CreationChecks.cs`, istniejące RecoveryFolderChecks, ExtensionProviderChecks, `U/Features/AL.ResourceAdmission.Tests` i `I/Sessions/DomainLoad` mają wykazać następujące zachowanie.

- 16 równoległych prawidłowych lokalnych żądań na pustym hoście przy zatrzymanym kończeniu daje dokładnie 8 akceptacji. W osobnej próbie maksimum background wynosi 4 i mieści się w 8 wspólnych miejscach. Odmowa nie uruchamia procesu.
- Zły katalog, podmienione CLI, cofnięte zgody, nieobsługiwany profil, błąd providera, anulowanie, duplikat ID i wyjątek Dispose pozostawiają właściwy stan. Przy kolizji istniejący wpis pozostaje bez zmian. Każdy uzyskany token jest zwalniany dokładnie raz.
- Po detach i rozłączeniu żywy terminal nadal zajmuje miejsce. Równoczesny close, samoczynny exit i ReapAsync kończą sprzątanie tylko raz. Po zakończeniu wszystkich procesów Snapshot wraca do stanu początkowego. Stary klient v1 obsługuje pięć ścieżek na nowym hoście.

## M2 · zasoby i uprawnienia

### M2a · odczyt i zapis

| Operacja i rekord w **+** C/Control/ResourceOperations.cs | Odpowiedź | Decyzja hosta |
|---|---|---|
| resources → ReadSessionResources | TerminalResourceSnapshot | Przyłączony klient, także obserwator. Zachowaj obecną kolejność sprawdzania closed, membership i odczytu. |
| resources.cpu → SetSessionCpuLimit | TerminalResourceSnapshot | Aktywny writer, bieżąca epoka, żywy proces, limit dopuszczony przez politykę i przez Job. |
| domains → ListAdmissionDomains | TerminalDomainsSnapshot | Stan hosta z ResourceAdmission.Snapshot. Brak wymogu wybranego terminala. |
| domains.limit → SetDomainSlotLimit | TerminalDomainsSnapshot | Aktualny writer wskazanego terminala w tej samej domenie. Dotyczy liczby miejsc. |

1. **+** `L/SessionClient.Resources.cs` i `D/Sessions/Connection.cs`. Zachowaj identyczny format liczby w v1, dotychczasowe wyjątki i zachowanie obsługi starszego hosta. Identyfikatory modułów proponowane kolejno `al.session.resources`, `al.session.resources.cpu`, `al.session.domains`, `al.session.domains.limit`, wersja 1.
2. **+** `H/Sessions/OwnedSession.Resources.cs`. Wydziel handlery z `OwnedSession.ExecuteAsync`. Wykorzystaj ten sam gate i sprawdzenie lease.Current.Check co w ścieżce zapisu. Nie wchodź ponownie w ten sam SemaphoreSlim. Po uzyskaniu blokady ponownie oceń członkostwo, epokę oraz stan procesu. Zapis i odczyt wyniku należą do jednej operacji.
3. `H/Policies/CommandPolicy.cs` i `T/Windows/Jobs/WindowsJobResources.cs`. Zachowaj od 1 do 500 punktów bazowych, czyli od 0,01% do 5% CPU hosta. Provider może mieć niższy pułap. Zero i 501 są niepoprawne. Rozróżnij invalid_cpu_limit i cpu_limit_unavailable. Zachowaj Requested, Local, Ancestor oraz stany Unknown, Known, Unconfigured i Unsupported. Nie zamieniaj braku danych na zero.
4. **+** `H/Sessions/DomainControlHandler.cs`. Zachowaj weryfikację domeny, TryUpdateDomain i odmowy domain_mismatch oraz domain_limit_in_use. Zmiana CPU nie wywołuje TryUpdateReservation. Miejsce obejmuje cały SessionCeiling do końca procesu. Obecne API nie ustanawia globalnego limitu CPU.

### M2b · spójność Desktop

- `D/Sessions/SessionResourceAccess.cs` utrzymuje odrębne życie operacji UI i połączenia. Zamknięcie widoku przerywa oczekiwanie UI. Rozpoczętą wymianę trzeba bezpiecznie dokończyć lub zamknąć kanał w razie awarii. Nie dostarczaj spóźnionego wyniku do kolejnego terminala.
- `D/Resources/Monitoring/TerminalWindow.Resources.cs`, `ResourceInspector.cs`, `D/Commands/TerminalWindow.Alc.cs` i `D/Resources/Budgets/CpuBudgetApplication.cs` korzystają z jednego rozstrzygnięcia uprawnień. Zachowaj ApplyBudgetAsync, kontrolę generacji, PID właściciela, składu ekranów i epoki przed każdym zapisem. Projekt zapisany bez żywego hosta może zachować preferencję, ale nie może zgłosić zmiany OS.
- Plan wieloterminalowy jest sekwencją potwierdzonych zapisów. Jeśli kolejny zapis zostanie odrzucony, odwracaj wcześniejsze tylko przy zachowanym prawie, tej samej tożsamości i wartości nadal równej własnemu zapisowi. Gdy nie da się bezpiecznie potwierdzić stanu, pokaż częściowe wykonanie i pobierz świeże dane. Nie obiecuj atomowości między procesami.

**Odbiór M2.** W **+** `U/Apps/AL.SessionHost.Tests/ResourceControlChecks.cs` oraz **+** `U/Apps/AL.Desktop.Tests/ResourceRoutingChecks.cs` sprawdź obserwatora, odłączonego klienta, utratę prawa w kolejce, granice 0/1/500/501, niższy pułap providera, odmowę OS, wyjście procesu i zmianę właściciela po pierwszym zapisie. W dwóch oknach potwierdź zgodność Inspector, Commands i Budgets oraz brak zmiany liczby rezerwacji. Odmowa autoryzacji musi oznaczać zero wywołań TrySetCpuLimit.

## M3 · cykl życia sesji

### M3a · zdarzenia wewnątrz SessionHost

**+** `C/Control/SessionEvents.cs`. Rekordy implementują `Modules.IEvent`. Koperta przenosi generację, SessionId, kolejny numer w obrębie tej sesji i generacji oraz epokę, jeśli dotyczy. Bez treści terminala, argumentów, ścieżek, sekretów i identyfikatorów kanału klienta. Pierwszą wersję odbierają wyłącznie lokalni subskrybenci hosta. Desktop nadal pobiera stan przez v1.

| Zdarzenie | Miejsce i warunek emisji | Przypadek bez emisji |
|---|---|---|
| SessionCreated | SessionDirectory po TryAdd, stan początkowy obejmuje twórcę i epokę | błąd startu lub duplikat |
| SessionAttached | OwnedSession.Control przy faktycznym dodaniu członka | ponowne attach tego samego klienta |
| WriterChanged | przejęcie, skuteczny claim lub zwolnienie prawa | stara epoka albo brak zmiany właściciela |
| SessionDetached | OwnedSession.LeaveAsync po usunięciu członka, także przy utracie połączenia | drugie rozłączenie |
| CpuLimitChanged | potwierdzona zmiana w handlerze CPU | odmowa lub ponowny zapis tej samej wartości |
| SessionEnded | zwycięzca RemoveAsync po zakończeniu sprzątania z wynikiem close, exit, drain failure lub shutdown | drugi reap, samo odłączenie |

**+** `H/Sessions/SessionEventBuffer.cs` rejestruje niemutowalny opis zmiany w jej punkcie zatwierdzenia. Rezerwuj kolejność startu przed udostępnieniem wpisu równoległym wywołaniom. Nie publikuj nieudanego startu. Dla odchodzącego writera ustal kolejność WriterChanged, potem SessionDetached. Zdarzenie końcowe zamyka sekwencję. Błąd sprzątania ma być widoczny w wyniku. Nie wykonuj kodu odbiorcy ani operacji IPC pod gate.

### M3b · powolny odbiorca i utrata

**+** `H/Hosting/SessionEventDispatcher.cs` odpowiada za ograniczoną kolejkę, IPublisher i ISubscriber. Na początek sprawdź 256 pozycji na odbiorcę, pojedynczy czytnik i nieblokujący zapis. Przy pełnej kolejce oznacz potrzebę synchronizacji poza samą kolejką, zwiększ licznik utraty i odtwórz stan z autorytatywnego katalogu. Zsynchronizuj również utratę ostatniego zdarzenia, nawet gdy nie nadejdzie kolejne. Usuń nieistniejące terminale, odrzuć starą generację i duplikaty. Projekcja administracyjna nie powinna zależeć od praw losowego klienta.

Wymagana jest pojedyncza rejestracja rzeczywistej zmiany w hoście. Nie gwarantujemy dostarczenia każdego zdarzenia po awarii. Subskrybent nie nadaje praw, nie sprząta procesów i nie zwalnia tokenów. Awaria odbiorcy nie może zmienić odpowiedzi na zatwierdzoną komendę. Ewentualna subskrypcja Desktop wymaga osobnego uzgodnienia wersji, filtracji odbiorców i zachowania klienta v1. Nie dopisuj powiadomień do strumienia odpowiedzi Lane.

**Odbiór M3.** W **+** `U/Apps/AL.SessionHost.Tests/SessionEventChecks.cs` zatrzymaj odbiorcę, wymuś kolejkę o pojemności 1, pomiń ostatnią zmianę, wstrzyknij duplikat, wyjątek i restart generacji. Porównaj stan po odbudowie z katalogiem. Przetestuj równoległy close, exit i disconnect. W trakcie przeciążenia drugi klient nadal otrzymuje odpowiedzi, PTY dostarcza dane, a zamknięcie hosta nie czeka bez końca.

## M4 · wspólny hosting i routing

### M4a · wybór zależności na podstawie próby

Pracę można zacząć po M0 w osobnym katalogu `spikes/ModuleAppsHosting/`. Bez zmian w produkcyjnym grafie. Sprawdź tę samą operację list, komendę claim i zdarzenie WriterChanged w trzech wariantach z identycznym scenariuszem błędu i zatrzymania.

| Wariant | Źródła | Pytanie rozstrzygające |
|---|---|---|
| A · statyczny adapter AL | M/AL.Modules.Core/ModuleContracts.cs, ModuleGraph.cs, ModuleHost.cs i R01 RuntimeFactory | Czy można współdzielić cykl życia i typowane trasy przy zachowaniu małej publikacji? |
| B · ModuleApps Core | platform/Core/Composition.cs, Dispatch.cs, ReceiverTable.cs, Transport.InProcess/InProcessTransport.cs | Czy publiczne API 0.3.0 pozwala użyć oficjalnego routingu bez własnego serwera HTTP i drugiego IPC? |
| C · ModuleApps Hosting | platform/Hosting/ModuleAppBuilder.cs, ModuleCollection.cs, HostRuntime.cs i Hosting.csproj | Czy pełny hosting daje korzyść przy zależnościach Microsoft.AspNetCore.App, AspNetCore oraz Transport.IPC? |

Dla każdego zapisz publiczne API, liczbę dodatkowych pakietów, rozmiar, start, pamięć, ostrzeżenia trim/AOT, otwierane endpointy i test anulowania. Odrzuć wariant wymagający wyłączenia ochrony IPC, zmiany przypiętego upstreamu, runtime codegen lub dodatkowego nasłuchu bez uzasadnienia. Preferuj oficjalny routing, jeżeli przejdzie te same bramki co adapter. Jeżeli tylko A przejdzie, nazwij wynik wspólnym adapterem AL i jawnie pozostaw pełny hosting ModuleApps otwarty. Wynik opisz w **+** `docs/adr/SESSION-MODULE-HOST.md`.

### M4b · integracja wybranego wariantu

1. **+** `H/Hosting/SessionModuleHost.cs` składa zasoby, katalog, handlery oraz odbiorców. Zdefiniuj pojedynczego właściciela ResourceAdmission, cyklu życia procesów i dispatcherów. Utrzymaj jawny graf bez cyklu katalog–zdarzenia–katalog. Subskrybenci otrzymują wąski odczyt stanu po utworzeniu katalogu.
2. **+** `H/Hosting/SessionRoutes.cs` rejestruje 6 istniejących, 5 tworzących i 4 zasobowe operacje. Wymuś unikalność pary ID i wersji oraz jednego handlera na żądanie. Błąd kompozycji ma wystąpić przed otwarciem listenerów. Pozostaw `SessionControlRoute` na granicy v1. Nie przenoś do modułów zasad uwierzytelnienia transportu.
3. `H/Program.cs` zachowuje mutex i OwnerLifetime. Uruchom moduły po wyborze właściciela, przed Listeners.Start. Przy zatrzymaniu zamknij przyjmowanie, anuluj pracę i zaczekaj na obsługiwane żądania, wykonaj ReapAsync(all: true), zakończ publikację, zatrzymaj odbiorców i zwolnij moduły w odwrotnej kolejności. Użyj finally również po błędzie workerów. Przetestuj częściowy start i podwójne Dispose.
4. `D/Sessions/Connection.cs` i `L/SessionClient.*` tworzą klientów związanych z konkretnym połączeniem. Nie uruchamiaj w oknie serwerowego katalogu ani powłoki. Współdziel kontrakty, mechanizm kompozycji i reguły tras. Stan procesu pozostaje lokalny dla danego hosta.
5. Przy wariancie A oceń widoczność wewnętrznych typów AL.Modules.Core. Nie dodawaj zależności hosta od EXE AL.Runtime. Jeśli potrzebny jest wspólny kod dispatch, oddziel generyczny mechanizm od Measurement, Grid i Display. Dla B lub C rozszerz jawne wejścia i blokady zależności dopiero po próbie.
6. Sprawdź `AL.slnx`, dotknięte csproj, `tools/r02/Release/projects.json`, `Release/sources.py`, `Release/evaluation.py`, `Installation/compatibility.py` i `I/WindowRecovery/run.py`. Uwzględnij całą zależność backendu w fingerprint. Zmiana kodu hosta może legalnie obrócić generację. Nie fałszuj zgodności, aby zachować PID.

**Odbiór M4.** Testy kompozycji odrzucają nieznaną zależność, cykl, duplikat trasy i brak handlera. Test startu z błędem sprawdza zamknięcie już utworzonych elementów. Sprawdź wszystkie 15 tras sterowania, błędny kanał, odmowy, anulowanie, zgodność starszego klienta i dwa niezależne okna. Pozostałe polecenia v1, np. shells, capabilities i kontrola workerów, zachowują dotychczasową obsługę. Decyzję o przeniesieniu tych tras podejmij osobno.

## M5 · porównanie wydajności i pamięci

**Metoda do zatwierdzenia w M0.** Poniższe progi są propozycją do sprawdzenia w pilotażu. A to 8678193, B to konkretny commit po M4. Do diagnostyki zachowaj także ostatnie zaliczone M1, M2 i M3. Mierz produkcyjne Release Native AOT i powtórz osobno managed Release. Nie mieszaj konfiguracji w jednej statystyce. Debug służy wyłącznie do sprawdzenia działania.

| Próba | Powtórzenia na wariant | Obserwacja |
|---|---|---|
| Start bez hosta i otwarcie widoku na żywym hoście | po 30 par dla każdego stanu | od startu procesu do pierwszej poprawnie narysowanej ramki i ACK polecenia testowego |
| Tworzenie, attach, claim, take, detach, close | 10 niezależnych par przebiegów po 30 cykli | czas odpowiedzi klienta osobno dla każdej operacji, wyjście procesu i powrót miejsca |
| Odczyt zasobów i CPU | 10 par po 100 odczytów i 30 zmian | p50/p95/p99, odmowy, wartość zwrócona i odczytana z Job |
| 1, 4 i 8 terminali, dwa okna, 16 równoległych klientów | 10 par dla każdego scenariusza | przepustowość, odmowy, długość kolejki i czas reakcji niezależnego terminala |
| Duży wydruk i interaktywne echo | 10 par na rozmiar, stałe dane 1 i 16 MiB | czas do pierwszego i ostatniego znacznika, ACK, renderowanie, CPU oraz bajty/s |
| Pamięć po rozgrzaniu | 5 par po 10 min, próbka co sekundę | osobno Desktop, SessionHost i drzewo potomne. Private Bytes, Working Set, CPU, uchwyty, wątki oraz powrót po zamknięciu 8 procesów |
| Długie życie i przeciążony odbiorca | po 60 min A i B, końcowa próba zablokowanego konsumenta w B | trend po rozgrzaniu, szczyty, utracone zdarzenia, odbudowy, zwolnione rezerwacje i zakończenie właściciela |

1. Użyj identycznych wersji Core, ModuleApps, ConPTY, konfiguracji ekranu, profilu i limitów. Nowy GUID instancji na przebieg. Zachowaj ścieżkę pomiarową poza zwykłym profilem. Używaj deterministycznego fixture, a dla próby użytkowej PowerShell wylistuj tę samą wygenerowaną strukturę katalogów. Osobno raportuj czas powłoki i czas od pierwszej ramki do wyświetlenia ostatniej.
2. Przeprowadź pilotaż A/A przed M1. Zamroź ziarno i kolejność par AB/BA, trzy rozgrzewki na scenariusz, metodę liczenia percentyli oraz wykluczenia. Nie używaj rozgrzanej instancji do próby startu bez hosta. Powtórz A po zbudowaniu B na tej samej maszynie. Brak stabilności A/A oznacza wynik nierozstrzygnięty. Nie zmieniaj progu po obejrzeniu B.
3. Zapisuj JSONL z wersją, hashem programu, trybem, ID pary, scenariuszem, liczbą sesji, operacją, czasem monotonicznym, wynikiem i próbkami procesów. Timeout i awarie zachowuj jako osobne wyniki. Nie sumuj working set jako pamięci prywatnej. Nie zapisuj danych powłoki. Skompresowany raport ma umożliwić ponowne obliczenie wyników.
4. Porównuj sparowane przebiegi. Podaj medianę, p95, liczbę próbek i różnice w jednostkach oraz procentach. Raportuj p99 dopiero od 1000 obserwacji, w pozostałych przypadkach podaj maksimum. Przedział 95% wyznacz przez bootstrap całych par przebiegów. Nie traktuj sekund z jednego procesu jako niezależnych powtórzeń.
5. Oddziel testy R01 brokera od pomiarów rzeczywistego SessionHost. Nie zmieniaj historycznych danych RC06 ani harmonogramu T10/P10. [Narzędzia walidacji](../../tools/r02/README.md) opisują odrębne pomiary kompozytora.

### Proponowane kryteria decyzji

| Miara | Próg dla B względem A |
|---|---|
| Poprawność i uprawnienia | zero nieuprawnionych operacji, zagubionych rezerwacji i podwójnych uruchomień. Poprawna odmowa przy przeciążeniu jest oczekiwana |
| p95 startu i utworzenia | wzrost do większej z wartości 5% lub 20 ms |
| p95 gorących operacji sterowania | wzrost do większej z wartości 10% lub 1 ms |
| p95 echa i przepustowość PTY | wzrost opóźnienia do większej z wartości 5% lub 2 ms, spadek przepustowości do 3% |
| Mediana Private Bytes po rozgrzaniu | wzrost do większej z wartości 5% lub 3 MiB dla hosta i oddzielnie dla Desktop |
| Stabilność | brak rosnącej liczby osieroconych procesów i rezerwacji. Po rozgrzaniu przyrost pamięci w godzinę najwyżej o 2 MiB większy niż w A, osobno dla każdego procesu |
| CPU bez obciążenia | wzrost najwyżej o 0,25 punktu procentowego CPU maszyny |
| Koszt publikacji | podaj rozmiar całej paczki i czas kompilacji. Wzrost rozmiaru powyżej 10% wymaga osobnego uzasadnienia w ADR |

Dla miar z powtarzanych prób cały przedział po dopuszczalnej stronie oznacza zaliczenie. Przecięcie progu wymaga powtórzenia z większą liczbą par. Przedział w całości po stronie regresji blokuje wdrożenie. Jednogodzinny przebieg jest kontrolą stabilności bez estymacji statystycznej. Brak decyzji lub naruszenie poprawności zatrzymuje przełączenie trasy. Wróć do ostatniej zaliczonej wersji i porównaj pierwszy wadliwy etap. Nie uruchamiaj ponownie częściowo wykonanej komendy.

## Powtarzalny odbiór i przekazanie

Poniższy szablon dotyczy katalogu głównego AL, PowerShell 7 na Windows x64, po przygotowaniu [zależności](../../README.md#build-from-source). Ustaw `$core` na pełną ścieżkę do przypiętej DLL. Testy integracyjne wymagają sesji interaktywnej. Podczas odbioru po każdym etapie wybierz odpowiednie programy z rozwiązania. Przed M5 wymagane są oba pełne przebiegi.

~~~powershell
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ("AL-module-" + [guid]::NewGuid())
$modules = (Resolve-Path artifacts/dsModuleApps).Path
function Invoke-AlModuleCheck {
    rtk proxy @args
    if ($LASTEXITCODE) { throw "Failed ($LASTEXITCODE) $($args[0])" }
}
foreach ($mode in 'Debug','Release') {
    $out = Join-Path $root $mode
    Invoke-AlModuleCheck dotnet build AL.slnx -c $mode "-p:CorePath=$core" "-p:ModuleAppsRoot=$modules" --artifacts-path $out
    $suites = @(Get-ChildItem "$out/bin" -Directory -Filter '*.Tests')
    if ($suites.Count -lt 13) { throw 'Missing test projects' }
    foreach ($suite in $suites) {
        $exe = @(Get-ChildItem $suite.FullName -Recurse -Filter "$($suite.Name).exe")
        if ($exe.Count -ne 1) { throw $suite.Name }
        Invoke-AlModuleCheck $exe[0].FullName
    }
    Invoke-AlModuleCheck dotnet "$out/bin/DesktopDpi/$($mode.ToLowerInvariant())/DesktopDpi.dll"
}
Invoke-AlModuleCheck python -B -m unittest discover -s tools/r02
Invoke-AlModuleCheck pwsh -NoProfile -File tools/r01/verify.ps1 -ModuleAppsRoot $modules -Full
$stage = Join-Path $root release-aot
Invoke-AlModuleCheck python -B -u tools/r02/publish.py $stage --core $core --tests --audit-inputs --retry-task-host
Invoke-AlModuleCheck python -B tools/r02/regression.py $stage "$root/regression"
Invoke-AlModuleCheck python -B tools/r02/runtime_probe.py $stage "$root/update"
Invoke-AlModuleCheck python -B tests/Integration/WindowRecovery/run.py "$stage/lab"
~~~

Dołącz [próby dwóch publikacji i cyklu życia](../../tools/r02/README.md), DesktopDpi, testy AOT Debug, oba launchery, wygasanie hosta i izolację instalacji. Warianty starego i nowego klienta badaj przez zaufane, przypięte paczki testowe. Utrzymaj sprawdzanie tożsamości obrazów. Odmowa podłączenia niezatwierdzonego obrazu jest prawidłowa.

**Dowody.** Dla każdego etapu utwórz oddzielny katalog `docs/evidence/IT-0011B/ModuleApps/M<n>/`. Zapisz commit, wersje, zakres i wynik każdego testu, skróty artefaktów, odrzucone warianty, otwarte ryzyko, decyzję oraz następny krok. Zachowaj także pierwszą nieudaną próbę. Do repozytorium trafiają oczyszczone dane i skrypty, duże paczki zostają w artifacts. Dodaj nowe dowody do zakresu SoftwareGraph. Zaktualizuj brief, wykonaj snapshot i preview względem zapamiętanego poprzednika, opublikuj po sprawdzeniu różnic i potwierdź CURRENT oraz wykrycie STALE. Wynik SoftwareGraph i odbiór AL oceniaj osobno.

**Pierwszy przydział po przyjęciu planu.** M0, bez zmian zachowania hosta. Zacznij od testu zajęcia ostatniego miejsca i odmowy dziewiątego startu. Po zwolnieniu jednego terminala wyślij dwa równoczesne żądania. Tylko jedno powinno uzyskać miejsce. Utrwal stan rezerwacji i liczbę faktycznych startów. Powtórz na obu implementacjach z niezależnym stanem.
