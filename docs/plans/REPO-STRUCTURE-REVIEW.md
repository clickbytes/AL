# AL — przegląd struktury repozytorium i granic modułów

Stan roboczy 19.12.2026, baza Git `e0cc4bf`, wraz z lokalnymi zmianami i nowymi plikami. Dokument jest propozycją. Zakres obejmuje architekturę AL, projekty, testy i proces wydawniczy. Zewnętrzny ModuleApps oceniam na granicy integracji z AL. Nie analizowałem wnętrza oddzielnego repozytorium ModuleApps ani SoftwareGraph.

## Decyzja

Najpierw uporządkować nawigację w rozwiązaniu i rozdzielić właścicieli stanu w Desktop. Zachować ścieżki projektów do czasu uniezależnienia publikacji od położenia plików. Wspólne kontrakty umieścić ponad implementacjami w obrębie danego protokołu. Wydzielić mały rdzeń cyklu życia modułów. Pozostawić osobne protokoły brokera i sesji.

### Stan bazowy

Policzyłem fizyczne linie z pustymi i komentarzami, pliki C# pod głównym `src/` bez bin i obj oraz deklaracje ProjectReference w XML. Wykluczyłem lokalne zagnieżdżone drzewo `AL/`, które w wynikach CodeGraph powiela ścieżki. Liczby opisują rozkład kodu, nie mierzą złożoności wykonania.

| Obszar | Pliki C# | W katalogu projektu | Linie |
|---|---:|---:|---:|
| Desktop | 119 | 119 | 18 894 |
| Runtime | 30 | 2 | 1 646 |
| Terminal | 16 | 16 | 1 367 |
| SessionHost | 13 | 13 | 1 119 |
| Workspaces | 11 | 11 | 1 011 |
| Pozostałe 8 projektów | 32 | 32 | 2 241 |
| Razem | 221 | 193 | 26 278 |

13 projektów, 19 referencji wewnętrznych i jedna warunkowa zewnętrzna. Sortowanie topologiczne deklaracji nie wykazało cykli. To graf statyczny bez ewaluacji MSBuild. Wiele małych projektów już zapewnia izolację. Desktop skupia 72% linii, a sam typ TerminalWindow zajmuje 35 plików i 5 922 linie. Kolejne 23 pliki Desktop z Probe w nazwie mają 4 675 linii. Nie wynika z tego ich rozmiar w obrazie AOT.

## Ustalenia według ryzyka

### 1. Przenosiny zmieniają tożsamość instalacji i kompletność publikacji

[`publish.py` L63–81](../../tools/r02/publish.py#L63) kopiuje zamkniętą listę katalogów oraz składa ścieżki projektów z nazw aplikacji. Nowy projekt poza listą może działać lokalnie i zniknąć z izolowanej kompilacji. To samo dotyczy przyszłych Directory.Build.props, Directory.Packages.props i global.json w korzeniu. [`current_release.py`](../../tools/r02/current_release.py) porównuje źródła z manifestem.

[`session_runtime.py` L23–33](../../tools/r02/session_runtime.py#L23) wyłącza z klucza hosta trzy prefiksy UI. Pozostałe ścieżki src wchodzą do skrótu razem z zawartością. Brak starego prefiksu SessionHost kończy się błędem missing host inputs.

Próba na rzeczywistej funkcji fingerprint z syntetycznymi danymi. Stałe wejście src/AL.SessionHost/Program.cs o wartości same, drugi plik o wartości same, manifest x64/OpenConsole.exe = a i conpty.dll = b, pusty słownik build. Pokazano 12 pierwszych znaków klucza.

| Drugi plik pod src | Klucz |
|---|---|
| AL.Desktop/TerminalWindow.cs | fa21f5df08f0 |
| AL.Desktop/Shell/TerminalWindow.cs | fa21f5df08f0 |
| Apps/AL.Desktop/TerminalWindow.cs | 1be6c6fea963 |
| AL.Terminal/JobNative.cs | 721fc4bb5fca |
| AL.Terminal/Windows/JobNative.cs | 6d90dc0b7076 |

Sam ruch wewnątrz Terminal też zmienia klucz. To konserwatywna izolacja. Nie dowodzi utraty sesji. Zachować pełne ścieżki w manifeście, dopuścić nową wersję hosta przy zmianach backendu i przetestować działające stare sesje. Nie usuwać ścieżek z hasza tylko po to, by zachować klucz.

**Zmiana** — jeden katalog danych o projektach dla skryptów R02 z identyfikatorem, ścieżką, przynależnością do publikacji i wpływem na zgodność. Sprawdzać go względem domknięcia referencji obu EXE i wejść spoza projektów. Nieznany projekt ma przerwać weryfikację. Zachować wpływ Session.Client na klucz mimo braku referencji z hosta. Osobno sprawdzać pełną aktualność wydania UI i zgodność hosta.

### 2. TerminalWindow jest wspólnym właścicielem zbyt wielu operacji

[`TerminalWindow.cs` L20–34](../../src/AL.Desktop/TerminalWindow.cs#L20) tworzy widok, kontroler, obsługę rozszerzeń i timer. Każda część partial może zmienić ten sam stan. [`TerminalWindow.Snapshots.cs`](../../src/AL.Desktop/TerminalWindow.Snapshots.cs) łączy harmonogram zapisu, przygotowanie ekranów, instalację widoków, podłączanie sesji i sprzątanie. Zmiana zasad zapisu wymaga rozumienia cyklu życia okna.

**Pierwszy pionowy podział** — zapis i odtwarzanie układu.

1. Wydzielić obiekt zapisu na okno. Przenieść timer, stan oczekującego zapisu i końcowe opróżnienie kolejki. Widok przechwytuje dane na wątku UI. Istniejący WorkspaceSaveQueue zachowuje kolejność dla całego workspace, również przy wielu oknach.
2. Pozostawić walidację, plan i reguły ponownego podłączenia w AL.Workspaces. Rozwinąć istniejący WorkspaceRestoreCoordinator o koordynację przygotowania i zatwierdzenia. Adapter okna tworzy i usuwa widoki. Zachować zasadę, że po błędzie zamyka się wyłącznie okna utworzone przez daną próbę.
3. Przenosić pola razem z operacjami. Przekazywać dane i wąskie funkcje okna. Obiekt wymagający całego TerminalWindow do każdej operacji nadal ma pełne sprzężenie.
4. Następnie wydzielić wykonywanie poleceń, odzyskiwanie i zarządzanie budżetem. [`SessionController`](../../src/AL.Desktop/SessionController.cs) zachowuje jeden punkt serializacji, anulowania i kontroli generacji. Oddzielić od niego timer Avalonia i przygotowanie żądań CLI, domen oraz rozszerzeń. Nie tworzyć kilku niezależnych kolejek zapisujących do tej samej sesji.

Testy przed zmianą zachowania powinny objąć dwa zapisy z różnych okien, błąd pierwszego zapisu, zamknięcie w trakcie zapisu, anulowanie po częściowym attach, starą generację i zachowanie istniejącego właściciela. Wykorzystać WorkspaceSnapshotProbe, testy Desktop i DesktopDpi. Mierzyć liczbę pól stanu pozostałych w oknie i możliwość przetestowania reguł bez uruchomienia Avalonia.

### 3. Moduły, wspólny rdzeń i kontrakty

W AL działają dwa odrębne punkty integracji. [`AL.Contracts.csproj`](../../src/AL.Contracts/AL.Contracts.csproj) wskazuje na Abstractions z przypiętego ModuleApps 0.3.0. [`Grid.cs`](../../src/AL.Contracts/Grid.cs) definiuje operacje Grid. [`RuntimeFactory`](../../src/AL.Runtime/RuntimeFactory.cs) wiąże Grid i Display statycznie. Desktop i SessionHost używają AL.Session.Contracts i AL.Session.Transport. Żaden z nich nie ma w grafie AL.Runtime. Zewnętrzne rozszerzenia mają jeszcze osobną granicę procesu.

Docelowy układ logiczny obszaru modułów, gdzie strzałka oznacza zależność kompilacji.

```text
Modules/
  Core/                     ModuleGraph, ModuleHost, Registration, IModuleLifetime
  Contracts/Grid/           CountCells, GridMeasured, TerminalJson → ModuleApps.Abstractions*
  Dispatch/                 LocalClient, LocalPublisher → ModuleApps.Abstractions*
  BuiltIns/Grid/            GridModule → Core + Contracts/Grid
  BuiltIns/Display/         DisplayModule → Core + Contracts/Grid
  Hosting/                  RuntimeFactory, Measurement, Broker, ConsoleApi → powyższe
```

\* Skrót dla zewnętrznego platform/Abstractions/Abstractions.csproj. Core jest lokalnym mechanizmem AL. START.MD §2 opisuje ograniczenia dynamicznego Core upstream pod Native AOT. Utrzymać statyczne fabryki i generowane metadane JSON. Platforma nie powinna znać Grid, Avalonia, transportu sesji ani konkretnych modułów.

- Pierwszy kandydat na osobny projekt to **AL.Modules.Core** z dzisiejszego Runtime/Composition. Istnieje drugi konsument kompilujący źródła wprost, AL.Composition.Tests. Zachować możliwość testowania bez ModuleAppsRoot. Przenieść zależność testu na projekt, ograniczyć widoczność implementacji do hosta i testów. Udostępnić publiczne API dopiero dla rzeczywiście oddzielnych implementacji.
- AL.Contracts można najpierw pokazać w rozwiązaniu jako kontrakty Grid. Przy kolejnym niezależnym kontrakcie rozważyć nazwę AL.Grid.Contracts. Display subskrybuje zdarzenie producenta bez zależności od implementacji Grid. Nie wyprowadzać ogólnego Dispatch razem z Measurement, bo ten ostatni zna CountCells i GridMeasured.
- W AL.Session.Contracts rozdzielić foldery Protocol, Frames i Providers. [`ITerminalSession.cs`](../../src/AL.Session.Contracts/ITerminalSession.cs) zawiera też oba interfejsy dostawców. Rozważyć osobne Providers.Abstractions dopiero przy niezależnym wersjonowaniu dostawców. Zachować kształt komunikatów i obsługę serializacji.
- [`AL.Runtime.csproj` L16](../../src/AL.Runtime/AL.Runtime.csproj#L16) odwołuje się do AL.Resources. W kodzie Runtime nie znalazłem użycia ResourceAdmission. Używa go SessionHost. [`verify_runtime.py` L19–23](../../tests/PublishedAot/verify_runtime.py#L19) pomija ten projekt w spisie źródeł. Sprawdzić usunięcie referencji na buildzie managed i AOT albo objąć ją inwentaryzacją. Dodać do niej także nowy Core przy wydzieleniu. Nazwę przestrzeni AL.Runtime.Resources dostosować do AL.Resources po sprawdzeniu konsumentów.

## Mapa całego src

Pierwszą wersję zrealizować jako foldery rozwiązania AL.slnx z istniejącymi ścieżkami. Zachować osobne komendy budowania R01 i R02, ponieważ potrzebują innych wejść zewnętrznych. Grupy są nawigacją. Folder wewnętrzny powstaje tam, gdzie grupuje wspólnie zmieniane pliki.

| Grupa | Obecny projekt | Wewnętrzny podział i granica |
|---|---|---|
| Apps | AL.Desktop | Shell, Terminal, Sessions, Workspaces, Commands, Resources, Extensions, Settings, Diagnostics |
| Apps | AL.SessionHost | Hosting i rejestr klientów, Sessions i własność, Policies, Extensions z backoff i providerami. Program składa implementacje |
| Modules | AL.Runtime | Zachować Composition do ekstrakcji. Podzielić Broker na Ownership, Pipes i Protocol. Authorization pozostawić niezależne |
| Modules | AL.Contracts | Kontrakty Grid i kontekst JSON, bez zależności od hosta |
| Sessions | AL.Session.Contracts | Protocol, Frames, Providers. Bez kodu Windows |
| Sessions | AL.Session.Client | SessionClient, Lane, OwnerConnection i HostLauncher pozostawić razem do wzrostu projektu |
| Sessions | AL.Session.Transport | Oddzielić logicznie Wire od Installation, PeerAuthenticator i ImagePins. Wspólna weryfikacja po obu stronach |
| Terminal | AL.Terminal | Windows/ConPty, Windows/Jobs, Screen, Sessions, ExtensionWorkers. Zachować izolację kodu natywnego |
| Features | AL.Workspaces | Snapshots, Restore, Layout, Persistence/Sqlite. Planowanie bez SQL. Wydzielenie adaptera SQLite przy potrzebie niezależnego builda |
| Features | AL.Discovery | CliDiscovery i Resume. IResumeAttemptStore należy do konsumenta. ResumeSqliteStore realizuje port w warstwie trwałości |
| Features | AL.Commands | AlcParser, AlcDispatcher i AlcHistory jako język poleceń, CapabilityRegistry ze schematem jako katalog |
| Features | AL.Extensions | Walidacja pakietu i manifestu obok protokołu. Uruchamianie workerów pozostaje po stronie hosta |
| Features | AL.Resources | Zachować małą bibliotekę zasad przydziału. Rozdzielić od UI budżetów i limitów systemu Windows |

### Gdzie szukać funkcji w Desktop

| Katalog | Pierwsze przenosiny |
|---|---|
| Shell | TerminalWindow, Chrome, Layout, Dialogs, Startup i AlDialogHost |
| Terminal | TerminalView, TerminalPainter, TerminalGrid, TerminalInput, TerminalTheme, Search i archiwum w podkatalogu Archive |
| Sessions | Connection, SessionController, AttachmentState, zakładki, przegląd hostów, Recovery |
| Workspaces | Panes z PaneHeader i PaneFooter, Screens, Catalog, Snapshots z kolejką i koordynatorem |
| Commands | CommandsPanel, CommandPalette, Alc i skróty |
| Resources | Monitoring z próbkowaniem, Budgets z planem i edytorem, Domains |
| Extensions i Settings | ExtensionHostService i widoki rozszerzeń, osobno preferencje i SettingsView |
| Diagnostics | Probes pogrupowane według scenariusza, obserwacje renderowania |

[`Program.cs`](../../src/AL.Desktop/Program.cs) wybiera próby po argumentach EXE. Zachować te punkty wejścia w publikowanym obrazie. Do tests przenosić sterowanie zewnętrzne i asercje tam, gdzie zachowuje się pomiar tego samego EXE. Nie rozdzielać projektu na dwa obrazy bez ponownego ustalenia porównywalności pomiarów.

## Repozytorium poza src

- **tests** — zachować Unit, Integration i PublishedAot. Grupować projekty według tych samych obszarów w rozwiązaniu. Przed ruchem poprawić bezpośrednie Compile Include w AL.Composition.Tests, AL.Commands.Registry.Tests (TerminalTheme.cs), ExternalWorkerFixture (JobNative.cs) oraz zależność DispatchTrace od trzech plików TerminalFixture. Sprawdzić, czy test rejestru bada faktyczne motywy produktu. W takim przypadku użyć lekkiej biblioteki danych albo testu integracji Desktop. Nie dodawać Avalonia do testu parsera. Zachować niezależność fixture procesu zewnętrznego.
- **tools** — pozostawić r00, r01 i r02 jako stabilne wejścia. W r02 są 42 pliki Python bezpośrednio w katalogu. Grupować implementację według publikacji, instalacji, uruchamiania prób i analizy pomiarów. Zachować importy i wywołania z run.ps1, run-debug.ps1 oraz skryptów Bash. SoftwareGraph jest submodułem z własnym cyklem zmian.
- **docs** — dodać do nawigacji oddzielne odsyłacze do bieżącej architektury, ADR, planów i dowodów. Zachować identyfikatory iteracji, historyczne ścieżki evidence i wersjonowane handoffs. Przy zmianach sprawdzić aktywne scope.json i listy watch. Nie przepisywać dawnych wyników.
- **spikes** — dodać indeks prób według PTY, VT, IPC, AOT i procesów z odsyłaczami do decyzji. Zachować ścieżki, ponieważ próby czytają źródła sąsiadów i rejestrują ich skróty.
- **Korzeń** — kierować nowe lokalne wyniki do artifacts z podkatalogiem iteracji i próby. Przed zmianą ignorowania sprawdzić, które wyniki są dowodami. Nie usuwać lokalnych .artifacts-* ani zagnieżdżonego checkoutu. Ograniczyć wyszukiwanie do właściwego drzewa.

Uzupełnienie porównuje MVVM, podział stanu Desktop, granice modułów i kolejność zmian publikacji. [Przegląd wzorców i rekomendacje](REPO-ARCHITECTURE-RESEARCH.md).

## Kolejność wdrożenia i kontrola regresji

| Etap | Zakres osobnego PR | Warunek zakończenia |
|---|---|---|
| 1 | AL.slnx, mapa zależności, kontrola ścieżek i testy fingerprint | Wszystkie 13 projektów i 21 projektów testowych widoczne raz. Brak cykli i brakujących źródeł. Test zmiany UI, backendu oraz nieznanej ścieżki |
| 2 | Mechaniczne przenosiny wewnątrz Desktop z poprawką linku TerminalTheme | Bez zmian namespace i logiki. Lista kompilowanych plików zgodna po mapowaniu. Nowe wydanie UI, ten sam klucz hosta przy stałych pozostałych danych |
| 3 | Wydzielenie zapisu i odtwarzania, później pozostałe funkcje okna | Testy kolejności i wycofania operacji, próby snapshot, DesktopDpi i regresja na publikowanym EXE |
| 4 | AL.Modules.Core, testy kompozycji i manifest R01 | Test kompozycji bez checkoutu ModuleApps, pełny tools/r01/verify.ps1 z przypiętym checkoutem, managed i Native AOT |
| 5 | Uporządkowanie hosta i Terminal, opcjonalne fizyczne grupowanie projektów | Izolowana publikacja R02, zgodność klienta i hosta, stara sesja podczas aktualizacji, odtwarzanie i testy workerów |

Etap 4 można prowadzić niezależnie od 2–3 po ustaleniu zasad inwentaryzacji. Jeżeli foldery rozwiązania wystarczą do nawigacji, zachować fizyczne ścieżki projektów. Zmiany nazw assembly, przestrzeni nazw, kontraktów i ścieżek rozdzielać, by łatwo wycofać każdą z nich.

**Weryfikacja tego przeglądu** — inwentaryzacja plików i XML, analiza wybranych ścieżek wykonania, pięć prób fingerprint oraz 4/4 testy `rtk proxy python -B -m unittest discover -s tools/r02 -p test_session_runtime.py`. Bez zmian kodu, kompilacji .NET, publikacji AOT ani testu żywych sesji. Powyższe warunki odbioru dotyczą przyszłej migracji.
