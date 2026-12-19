# AL's Terminal
## Master Specification & Implementation Roadmap

**Wersja dokumentu:** 1.4 – propozycja techniczna do implementacji  
**Data:** 2026-12-18  
**Język:** polski; nazwy publicznych API, kodu i artefaktów po angielsku  
**Robocza nazwa repozytorium produktu:** `clickbytes/AL-TERMINAL` (nie zostało utworzone w ramach tego dokumentu)  
**Platforma referencyjna:** Windows x64; następnie Linux x64; macOS jako osobny etap  
**Platforma frameworka:** [ppotepa/ModuleApps](https://github.com/ppotepa/ModuleApps), 0.3.0, commit `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`  
**Stack docelowy:** C# / .NET 10 LTS / Native AOT / Avalonia / Skia / ModuleApps  

> A tribute to Al from Quantum Leap — the companion who was always there to help.

> **The user controls the machine. The agents operate within its boundaries.**

Dokument stanowi nadrzędną specyfikację produktu, decyzji architektonicznych, języka poleceń, systemu rozszerzeń, zarządzania zasobami oraz kolejności implementacji. Przykładowe API są projektowane dla AL; nie należy traktować ich jako istniejących interfejsów ModuleApps. Nazwa i dedykacja są hołdem dla serialu; AL ma własny interfejs, identyfikację wizualną i kod.

---

## Spis treści

1. [Wizja i granice projektu](#1-wizja-i-granice-projektu)
2. [Decyzje techniczne i punkty odniesienia](#2-decyzje-techniczne-i-punkty-odniesienia)
3. [Modułowa architektura EMA](#3-modulowa-architektura-ema)
4. [Host, sesje oraz interfejs](#4-host-sesje-oraz-interfejs)
5. [Transport i bezpieczeństwo IPC](#5-transport-i-bezpieczenstwo-ipc)
6. [Unified Capability Registry oraz rozszerzenia](#6-unified-capability-registry-oraz-rozszerzenia)
7. [AL Command Language – ALC](#7-al-command-language--alc)
8. [Resource Governor](#8-resource-governor)
9. [AI-first: discovery, adapters, NLP i MCP](#9-ai-first-discovery-adapters-nlp-i-mcp)
10. [Połączenia zdalne i rozszerzenia LAB](#10-polaczenia-zdalne-i-rozszerzenia-lab)
11. [Konfiguracja, bezpieczeństwo i trwałość](#11-konfiguracja-bezpieczenstwo-i-trwalosc)
12. [Kod źródłowy, zależności i podział repozytoriów](#12-kod-zrodlowy-zaleznosci-i-podzial-repozytoriow)
13. [Roadmap krok po kroku](#13-roadmap-krok-po-kroku)
14. [Testy, pomiary i bramki wydania](#14-testy-pomiary-i-bramki-wydania)
15. [Instrukcje dla agenta implementacyjnego](#15-instrukcje-dla-agenta-implementacyjnego)
16. [Ryzyka, decyzje otwarte i źródła](#16-ryzyka-decyzje-otwarte-i-zrodla)

<a id="1-wizja-i-granice-projektu"></a>
## 1. Wizja i granice projektu

AL's Terminal to natywne, lekkie środowisko do pracy człowieka i agentów AI. Działa jako zwykły terminal, ale posiada wspólną warstwę sterowania lokalnymi i zdalnymi sesjami, rozszerzeniami oraz realnymi zasobami systemowymi.

Główna motywacja: agenci CLI często wywołują kompilatory, interpretery, symulacje i inne procesy, które potrafią zająć znaczną część CPU, pamięci i I/O. Zwykła zakładka terminala nie jest wystarczającą granicą kontroli. AL ma izolować i nadzorować zarządzane drzewa procesów, ograniczać ich budżety, raportować faktyczne użycie i utrzymywać możliwie dobrą responsywność komputera.

### 1.1. Przykładowe użycie

- Otwórz AL. Zobacz wykryte CLI: Claude Code, Codex, Gemini CLI, Qwen Code, Copilot CLI, OpenCode, Aider lub inne zainstalowane narzędzia.
- Otwórz trzy zakładki, podziel wybraną na panele i przypisz każdemu agentowi projekt.
- Ustaw wspólny limit zarządzanych zadań oraz indywidualne limity sesji, np. 70% CPU i 96 GiB jako globalny profil roboczy na stacji 16 rdzeni / 128 GB RAM.
- Przełącz na tryb Commands i wpisz `terminal.style.font.size = 16`; podpowiedzi pochodzą z metadanych.
- Powiedz w Ask AL: „Kiedy zacznę używać komputera, ogranicz zadania badawcze”. AL pokaże plan poleceń i zastosuje zatwierdzoną politykę.
- Doinstaluj rozszerzenie SSH, SFTP, RDP albo LAB do współpracy z PULSE. Rozszerzenie działa na żądanie.
- Zamknij okno AL podczas pracy agentów. Otwórz je ponownie, sprawdź postęp i przejmij wejście w wybranym panelu. Po restarcie Windows odtwórz układ i wybierz rozmowy do wznowienia.

### 1.2. Zasady produktu

| ID | Zasada | Konsekwencja |
|---|---|---|
| P01 | AI-first, nie AI-dependent | Zwykła powłoka, ALC i governor działają bez modelu AI oraz bez dostępu do chmury. |
| P02 | Native-first | Natywny desktop; bez Electron i bez obowiązkowego WebView. |
| P03 | Local-first | Lokalna konfiguracja, historia, telemetria oraz rejestr agentów; jawne opcje połączeń zdalnych. |
| P04 | Provider-neutral | Dowolne CLI jest uruchamialne jako proces; specjalne adaptery zwiększają jakość integracji, nie warunkują podstawowej kompatybilności. |
| P05 | Extension-first | Funkcjonalności mają kontrakty i metadane. AL działa bez większości opcjonalnych rozszerzeń. |
| P06 | Resource-aware | Jednostki wykonawcze mają cykl życia, widoczne zużycie i politykę zasobów. |
| P07 | Explicit authority | Model AI planuje; tylko zwalidowana operacja z odpowiednimi uprawnieniami może zmienić stan aplikacji. |
| P08 | No hidden overhead | Brak stale uruchomionego modelu AI, niepotrzebnych daemonów i pollingu bez potrzeby. |
| P09 | SOLID, ze szczególnym naciskiem na SRP | Każdy moduł, typ i kontrakt ma określoną odpowiedzialność. Przy projektowaniu i przeglądzie wskazujemy, co może wymusić jego zmianę (§12.5). |

### 1.3. Non-goals

AL nie jest kolejnym rozbudowanym IDE ani systemem operacyjnym. Nie zastępuje dostawców LLM, edytorów kodu, PULSE, LINKZ ani platformy obliczeń rozproszonych. Nie zakłada przenoszenia żywych procesów między maszynami, uniwersalnej izolacji GPU czy automatycznej kontroli wszystkich aplikacji działających poza AL. Nie obiecuje pełnego wykrycia nieznanych CLI z dowolnej lokalizacji dysku. Nie tworzy własnego protokołu SSH/TLS ani pełnego języka programowania ogólnego przeznaczenia.

### 1.4. Priorytety produktu

Must-have pierwszego używalnego wydania: prawdziwy PTY, rozdzielne zakładki/panele, profile, podstawowe motywy, ALC z autocomplete, kontrola zarządzanego drzewa procesów, discovery AI CLI, monitor sesji, bogaty kontrakt rozszerzeń i dokumentowane pomiary. 

MVP nie wymaga RDP, własnego klienta FTP, obsługi zdalnych workerów, lokalnego LLM ani pełnego NLP. Najważniejszy wyróżnik – realne budżety dla agentów i ich dzieci – musi być sprawdzony przed pracą nad samym wyglądem.

<a id="2-decyzje-techniczne-i-punkty-odniesienia"></a>
## 2. Decyzje techniczne i punkty odniesienia

### 2.1. ADR: wybór technologii

| ID | Decyzja | Dlaczego | Warunek / ryzyko |
|---|---|---|---|
| ADR-01 | C# / .NET 10 LTS | Spójność z doświadczeniem właściciela, ModuleApps, dojrzałe asynchroniczne IO i interop. | Utrzymać kod i zależności zgodne z Native AOT; JIT zostaje dopuszczalny w osobnym workerze. |
| ADR-02 | Native AOT-first | Szybki start, samodzielna dystrybucja bez wymogu instalacji runtime .NET dla hosta. | AOT nadal zawiera GC; nie oznacza zerowych alokacji, mniejszego pliku ani zawsze wyższej wydajności. |
| ADR-03 | Avalonia + Skia | Natywny cross-platform desktop, bez przeglądarki, oficjalna ścieżka Native AOT. | Compiled bindings, test dostępności, IME, resize i renderingu rzeczywistej siatki terminala. |
| ADR-04 | Istniejący VT engine jako punkt wyjścia | Nie odtwarzać wszystkich sekwencji terminalowych od zera. | Audyt API, licencji, testów zgodności, AOT i kosztu renderingu przed przyjęciem biblioteki. |
| ADR-05 | ModuleApps jako fundament | Typed contracts, kompozycja, routing, worker supervision, kolejki i health już istnieją. | Nie importować webowego hosta do każdego procesu bez pomiarów. |
| ADR-06 | Process extension + IPC | Niezależny język, wersja i cykl życia pluginów; zgodność z ograniczeniami AOT. | IPC nie jest sandboxem. Kod z uprawnieniami użytkownika musi być traktowany jako zaufany lub osobno izolowany. |
| ADR-07 | Oddzielny Control Plane i Data Plane | Polecenia nie konkurują z dużym strumieniem PTY/RDP. | Ograniczony bufor i backpressure w obu kanałach. |
| ADR-08 | Opcjonalne C/Rust native libraries | Wykorzystać dopiero tam, gdzie pomiar lub dostęp do protokołu uzasadnia natywny komponent. | Stabilny C ABI, SafeHandle, jawne zarządzanie buforem; brak przeznaczania Rustowi całego Core na starcie. |
| ADR-09 | Windows-first | Potrzeby użytkownika, ConPTY i Job Objects, testy na docelowej stacji. | Nie wyciekać z Windows API do wspólnych kontraktów. Linux po osiągnięciu parytetu testów. |
| ADR-10 | Ręczny, mały parser ALC | Przewidywalna składnia i weryfikowalny plan operacji. | Bez kompilacji C# w runtime, bez wykonywania arbitralnego kodu w ALC. |

### 2.2. Baseline ModuleApps (stan repozytorium)

Recenzja dotyczy wersji 0.3.0, gałęzi `main`, commitu `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`.

Framework posiada:
- `IAppModule.Register(IModuleBuilder)`, typowane `IQuery<T>`, `ICommand<T>`, `IEvent`, zależności, routingi, pipeline i prywatną kompozycję DI.
- Wspólny envelope transportowy, in-process JSON copy i direct HTTP/2 IPC przez named pipes / Unix domain sockets.
- Worker group, stateless replicas, readiness, admission, drain, health checks, ograniczenia współbieżności, bounded queues, partition/round-robin/least-loaded, circuit breaker i ograniczone retry zapytań.
- Replikację do 64 slotów/pulę, 256 skonfigurowanych slotów w deploymencie; nie jest to dowód przepustowości ani gwarancja bezpiecznego wykorzystania pamięci.
- Telemetrię PID, working set, CPU time i obsługę stateless pool.
- Framework opisuje jeden host i zaufane procesy pod tym samym kontem; obecny IPC nie jest izolacją przed niezaufanym kodem ani gotowym klastrem wielomaszynowym.

Zapisane w repozytorium wyniki pomiarów (pojedyncze krótkie lokalne uruchomienia, niezweryfikowane ponownie):

| Warehouse replicas | Requests/s | Peak sampled RSS |
|---:|---:|---:|
| 1 | 2447.8 | 166.6 MiB |
| 2 | 2593.4 | 246.1 MiB |
| 4 | 2545.5 | 401.9 MiB |

Dwie repliki zwiększyły throughput ok. 6%, cztery zużyły wyraźnie więcej pamięci bez dalszego wzrostu. Osobny test sekwencyjny podał mediany 0.374 ms (1 proces), 0.914 ms (2), 1.683 ms (3); każdy przypadek obejmował także HTTP i JSON. Nie ekstrapolować do terminala. Suma RSS może liczyć współdzielone strony wielokrotnie. Źródło: [docs/measurements.md](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/docs/measurements.md).

### 2.3. Co blokuje bezpośrednie użycie Native AOT

| Kod istniejący | Konsekwencja | Docelowa zmiana |
|---|---|---|
| `platform/ModuleHost/Program.cs`: AssemblyLoadContext / LoadFromAssemblyPath | Zarządzane assembly ładowane dynamicznie – niezgodne z pełnym Native AOT. | Zachować Managed worker; dodać host generowany statycznie i niezależne EXE pluginów. |
| `platform/Hosting/Ipc/WorkerPlan.cs`: Type.GetType, constructor.Invoke | Dynamiczna aktywacja konkretnego typu i jego parametrów. | W AOT registry wygenerowany w buildzie, fabryki typowane, schema handshake. |
| `platform/Core/ReceiverTable.cs`, `ModuleServices.cs`: MakeGenericType, Activator.CreateInstance | Instancje generyczne i rejestracja rozwiązywane w runtime. | Wygenerowane dispatchery i bezpośrednie rejestracje typed handlers. |
| `platform/Core/MessageCodec.cs`: JsonSerializer bez JsonTypeInfo | Reflection-based serialization. | System.Text.Json source generation, jawne JsonTypeInfo dla wiadomości. |
| `platform/Hosting/ModuleAppBuilder.cs`: WebApplicationBuilder i typy rozszerzeń aktywowane refleksyjnie | Webowy runtime i dynamiczne fabryki w ścieżce hosta. | Headless/Desktop composition root oraz statyczne factory registry. |
| `platform/Hosting/Ipc/ExecutionPlanner.cs`, `WorkerPlan.cs`: zgodność MVID/fingerprint | Dobre dla jednej spójnej paczki, nie dla niezależnych wersji pluginów. | W obrębie jednej paczki zachować; external plugins negocjują ID operacji, wersję protokołu i hashe schematów. |

Istniejący Managed hosting i próbki webowe mają działać bez zmian. Nie dodawać `PublishAot` do całej solucji w nadziei, że problem zniknie. Każdy docelowy EXE ma przejść rzeczywiste publish, uruchomienie i testy funkcjonalne.

### 2.4. Kandydaci bibliotek (do spike'ów)

| Warstwa | Kandydat | Uwagi |
|---|---|---|
| UI | Avalonia + Skia | Native AOT, compiled bindings; własna kontrolka terminalowa lub zweryfikowany komponent. |
| VT | AvaloniaTerminal, XTerm.NET, analiza Devolutions Terminal | Devolutions potwierdza wykonalność .NET 10 / Native AOT / Avalonia, ale nie jest automatycznie zależnością AL. Zweryfikować możliwości, licencje, stabilność API, AOT, testy i zgodność TUI. |
| PTY | ConPTY / POSIX PTY przez LibraryImport i native shim | Unix fork/exec z procesu wielowątkowego wymaga bezpiecznej implementacji; można użyć istniejącego native helpera. |
| IO | System.IO.Pipelines, System.Threading.Channels | Bounded buffers; ograniczać kopiowanie i alokacje. |
| Format kontrolny | System.Text.Json + JsonSerializerContext | Jawnie wersjonowane schematy; brak reflection fallback. |
| IPC | NamedPipeServerStream, NamedPipeClientStream / Unix domain sockets | ModuleApps control transport; osobny streaming transport. |
| Storage | JSON dla konfiguracji, SQLite dla trwałych sesji i migawek | Jeden zapisujący broker, transakcje, migracje i test opublikowanego AOT z biblioteką natywną. |
| Auth | OS credential store, klucze SSH, agent SSH | Referencje do sekretów w profilach; nigdy plaintext w konfiguracji. |
| SSH/SFTP | SSH.NET, OpenSSH jako kompatybilny backend, ewentualnie Rust | Audyt zależności i test certyfikatów/host keys. |
| FTP/FTPS | FluentFTP | FTP niezabezpieczony wymagający jawnej zgody; FTPS z walidacją TLS. |
| RDP | IronRDP / FreeRDP (osobny proces lub native C ABI) | Test połączeń, NLA, grafiki i driverów; AOT i licencje warunkiem wyboru. |
| GPU | NVML dla NVIDIA, OS telemetry, opcjonalne adaptery | Monitoring zależy od sterownika i sprzętu. Brak gwarancji twardych limitów GPU. |
| Tests | xUnit, BenchmarkDotNet, procesy syntetyczne | Testować opublikowane artefakty AOT, nie tylko debug. |

<a id="3-modulowa-architektura-ema"></a>
## 3. Modułowa architektura EMA

**EMA – Elastic Modular Architecture**: moduł to logiczna funkcjonalność z kontraktami, a nie synonim procesu, sesji ani widoku. Termin jest nazwą roboczą naszej koncepcji, nie twierdzeniem o nowym standardzie.

### 3.1. Model jednostek

| Pojęcie | Identity | Stan / własność | Przykład |
|---|---|---|---|
| Module | module.id + contract version | Opis funkcjonalności; metadane, factory, deklaracje capabilities. | al.ssh |
| Placement / Instance | instance ID, host ID, generation | Uruchomiona implementacja modułu lub grupy modułów. | network-worker/01 |
| Session | stabilny GUID | Stan interakcji, strumień, przypisanie do resource domain. | SSH do lab01; codex session |
| View | view ID, session ID | UI, rozmiar, focus, scroll, układ. | Split pane B |
| Resource Domain | domain ID i parent ID | Budżet zasobów i kontrolowane drzewa procesów. | research |
| Work Item | task ID, owner, deadline | Praca kolejkowana, retry policy, wynik. | symulacja R07 |
| Host | host ID, capabilities | Lokalna maszyna lub zaufany remote runtime. | workstation-01 |

Każdy identyfikator pozostaje stabilny w obrębie określonej jednostki. PID nie jest tożsamością sesji. Uchwyt procesu / identyfikator grupy musi uwzględniać ponowne użycie PID.

### 3.2. Placement modes

- InProcess: zaufany, statycznie skompilowany moduł, wywołania typed.
- SharedWorker: kilka zgodnych modułów w jednym procesie; wspólny fizyczny budżet.
- DedicatedWorker: proces dedykowany do awarii, zasobów lub intensywnych zadań.
- ExternalProcess: niezależny EXE, niezależny release/cykl życia, handshake wire protocol.
- Remote: późniejszy, jawnie połączony runtime; nie udawać, że lokalne IPC daje automatyczne wsparcie remote.

Domyślnie lekki moduł zaufany działa in-process. Niezaufany plugin nigdy nie dostaje bezpośredniego dostępu do hosta. Uwaga: out-of-process ogranicza propagację awarii, ale sam w sobie nie ogranicza dostępu do plików, sieci, sekretów czy procesów tego samego użytkownika.

### 3.3. Architektura runtime

```mermaid
flowchart TD
    DESKTOP["AL.Desktop (Avalonia / AOT)"] --> CONTROL["AL Runtime: capability + session registries"]
    CLI["al CLI"] --> CONTROL
    PULSE["PULSE / LAB Adapter"] --> CONTROL
    CONTROL --> DISPATCH["ModuleApps dispatcher"]
    CONTROL --> SUP["Supervisor + Resource Governor"]
    DISPATCH --> CORE["Built-in modules"]
    DISPATCH --> EXT["External/shared/dedicated modules"]
    SUP --> OS["Native process containment"]
    SUP --> EXT
    CONTROL --> BROKER["Session Broker"]
    BROKER <--> STORE[("Session Store / SQLite")]
    BROKER --> TERMINAL
    SUP --> TERMINAL
    TERMINAL["Session host / VT engine"] --> DATA["Direct bounded binary streams"]
    EXT --> DATA
    DATA --> DESKTOP
```

Control Plane operuje na: komendach, zapytaniach, schematach, zdarzeniach, historii zmian, health i uprawnieniach. Data Plane odbiera, przetwarza i wyświetla bajty PTY/SSH, ramki RDP i transfer plików. Resource enforcement jest częścią zaufanego runtime, nie operacją autoryzowaną przez model językowy.

### 3.4. Lifecycles

- Install: manifest + weryfikacja schematu, wersji i zaufania. Sam import manifestu nie wykonuje kodu.
- Dormant: metadane dostępne do autocomplete, brak aktywnego procesu.
- Starting: uruchomienie, handshake, health, weryfikacja capabilities.
- Ready: można przyjmować pracę i tworzyć sesje.
- Active / Idle: praca lub oczekiwanie; idle oznacza brak zadań i brak niezbędnych otwartych sesji.
- Draining: wstrzymaj przyjmowanie nowych zadań, czekaj na zakończenie lub anulowanie.
- Stopped / Failed: zwolnienie uchwytów i budżetu; ograniczony restart z backoff.
- Uninstall: wyrejestrowanie capabilities; aktywne sesje rozpatrywane jawnie; zachowanie danych użytkownika domyślnie.

Przeniesienie bezstanowej funkcji między placementami może nastąpić po drain/restart. Nie migruj aktywnego ConPTY, RDP ani SSH przez zmianę wpisu katalogu. Zmiana widoku jest natomiast czystą operacją UI.

### 3.5. Skalowanie

- Różnicować liczbę sesji i liczbę workerów. 20 SSH sessions nie musi tworzyć 20 procesów hosta.
- Scale-out tylko dla pracy bezstanowej lub kontrolowanej partycjonowanej pracy z jawnym właścicielem stanu. Sesja stanowa pozostaje przypięta do owner instance i generacji.
- Minimum 0 replik dla rozszerzeń on-demand, jeśli nie mają wymaganej pracy lub sesji. Podstawowe usługi wymagane mają minimum 1.
- Autoscaler jest resource-aware: nie tworzy workerów bez dostępnego budżetu; uwzględnia kolejkę, CPU, commit/RSS, koszt procesu, czas uruchamiania i najnowszy stan domeny.
- Backoff/retry ma limit; nie ponawiaj komend mających skutki uboczne bez idempotency key i potwierdzonych zasad deduplikacji.
- Brownout: jeżeli komputer jest pod presją, odłóż zadania tła, ogranicz dalsze admission lub zmniejsz współbieżność. Nie restartuj żywych sesji bez uzasadnienia.
- Pomiar skalowania: throughput, p95/p99, private bytes/PSS, RSS, CPU time, queue delay, błędy, responsywność. Nie optymalizuj wyłącznie liczby procesów.

<a id="4-host-sesje-oraz-interfejs"></a>
## 4. Host, sesje oraz interfejs

### 4.1. Procesy AL

Dla trwałych sesji `AL.Runtime` działa jako niezależny proces użytkownika. Desktop i CLI łączą się z jednym brokerem dla danego użytkownika i instancji AL. Przy równoczesnym starcie klientów tylko jeden runtime przejmuje rejestr sesji, zapis danych i nadzór nad drzewami procesów. Wariant jednoprocesowy można rozważyć wyłącznie dla sesji `Ephemeral`.

| Element | Owner | Cel |
|---|---|---|
| GUI | AL.Desktop | Okna, focus, docking, render, profile, menu, Command Palette. |
| Session Broker | AL.Runtime | Rejestr sesji, autoryzacja, routing, governor, zapis migawek i uzgadnianie stanu po awarii. |
| Session owner | AL.Runtime, dedykowany worker lub adapter zdalny | PTY/socket, rozmiar, stan VT, ograniczona historia i zamykanie procesu. |
| AI process | Sesja terminalowa | Dowolny zainstalowany CLI; nie musi implementować własnego API. |
| Plugin worker | Module instance | Opcjonalny provider z ograniczeniami i certyfikowanymi capabilities. |

Runtime startuje na żądanie bez podwyższonych uprawnień. Działa, dopóki obsługuje sesje lub klientów. Po zakończeniu ostatniej pracy i odłączeniu klientów kończy zapis i wychodzi. Aktualizacja GUI dopuszcza ponowne podłączenie po negocjacji wersji IPC. Przy niezgodności klient zgłasza konflikt i pozostawia działający runtime do czasu zaplanowanego zamknięcia sesji.

### 4.2. Trzy tryby wejścia

| Tryb | Interpretacja | Przykład | Wynik |
|---|---|---|---|
| TERMINAL | Bajty klawiatury do PTY/połączenia | `dotnet build`, prompt dla Codex | Output procesu |
| COMMANDS | ALC i Capability Registry | `terminal.style.font.size = 16` | Zmiana stanu UI lub runtime |
| ASK AL | NLP → usystematyzowany plan → walidacja | „Ogranicz Claude do 20% CPU” | Podgląd i wykonanie operacji |

W każdym oknie/panelu użytkownik widzi aktywny tryb. Nie należy wysyłać komend ALC do shella, a tekstu shella do parsera ALC. Domyślne skróty są konfigurowalne, np. Ctrl+Shift+P – palette, Ctrl+Shift+Space – Commands, alternatywna kombinacja dla Ask AL. Przetestować kolizje z TUI; nie przechwytywać globalnie wszystkich skrótów agenta.

### 4.3. Wymagania desktopowe

- Zakładki, dzielenie pionowe/poziome, binary split tree, resize przez uchwyty, move/swap/close pane, detach/new window.
- Pane może prezentować terminal, inspector, pliki, RDP, ustawienia lub widok zadeklarowany przez zaufane rozszerzenie. Powierzchnia może być inna niż terminal.
- Profile per shell/agent/workspace; dziedziczenie theme, font, font size, cursor shape, colors, opacity, keymap i scrollback.
- Natywne okna, wielomonitorowość/DPI, poprawne IME, tekst Unicode i ligatury w zakresie zaimplementowanego engine, dostępność, wybieranie, clipboard, wyszukiwanie w scrollback.
- Agent discovery, szybkie otwarcie sesji, wskaźnik CPU/RAM użycie/limit, rozróżnienie limitu faktycznie wyegzekwowanego od wartości żądanej.
- UI nie renderuje każdej zmiany telemetrii z maksymalną częstotliwością. Batch terminal damage/dirty cells; repaint tylko po nowych danych, zmianie focus, rozmiaru, animacji lub kursora.
- Zasada renderera: nie alokuj nowego obiektu dla każdego znaku; ogranicz bufor scrollback per session i globalnie. Renderuj tylko widoczne wiersze.

### 4.4. Terminal engine / kompatybilność

Rzeczywisty PTY (ConPTY na Windows, POSIX PTY na Unix) jest odrębny od emulatora VT i renderera. Primitive process streams (stdout/stderr redirect) nie są równoważne PTY, szczególnie dla interaktywnych CLI. W trybie degradacji UI ma jawnie oznaczyć ograniczenia.

Testy muszą objąć: CSI/OSC, ALT buffer, SGR, cursor addressing, resize, bracketed paste, Unicode/wide chars, backspace, mouse reporting, Ctrl+C/EOF, TUI agentów, długie wyjście, przewijanie, Windows PowerShell, CMD oraz Bash, gdy dostępny. Funkcje terminalowe typu OSC 52 (clipboard) i URL mają kontrolowaną politykę bezpieczeństwa. Grafika terminalowa (Kitty/Sixel) jest opcjonalna i musi być ujęta w detection capabilities.

### 4.5. Session i View

```csharp
// Proponowane kontrakty, nie aktualne API ModuleApps.
public readonly record struct SessionId(Guid Value);
public readonly record struct ViewId(Guid Value);
public readonly record struct DomainId(string Value);

public sealed record SessionInfo(
    SessionId Id,
    string ProviderId,
    string OwnerInstance,
    long Generation,
    DomainId ResourceDomain,
    SessionState State,
    SessionPolicy Policy,
    int AttachedViewCount);

public enum SessionPolicy { Ephemeral, KeepAlive, Persistent, AutoResume, Checkpointed }

public enum SessionState
{
    Created, Starting, Running,
    Stopping, Stopped, Failed, Interrupted, Unknown
}

public interface ISessionProvider
{
    ValueTask<SessionInfo> OpenAsync(SessionRequest request, CancellationToken ct);
    ValueTask<SessionInfo> GetAsync(SessionId id, CancellationToken ct);
    ValueTask ResizeAsync(SessionId id, int rows, int columns, CancellationToken ct);
    ValueTask CloseAsync(SessionId id, CancellationToken ct);
}
```

Stan procesu i liczba widoków są niezależne. `Detached` oznacza działającą sesję z `AttachedViewCount == 0`. Zamknięcie panelu odłącza widok, a jawne zakończenie sesji uruchamia procedurę z §8.3. Tylko jeden klient naraz ma prawo wysyłać wejście i zmieniać rozmiar PTY. Po utracie połączenia jego uprawnienie wygasa. Pozostali obserwują sesję do czasu jawnego przejęcia sterowania.

### 4.6. Trwałość sesji i odtwarzanie pracy

| Polityka | Po odłączeniu ostatniego widoku | Po utracie procesu lub restarcie systemu |
|---|---|---|
| `Ephemeral` | Zakończ sesję i zwolnij zasoby. | Pomiń sesję w odtwarzaniu. |
| `KeepAlive` | Kontynuuj pracę pod nadzorem runtime. | W układzie można zachować pusty panel. |
| `Persistent` | Jak `KeepAlive`, dodatkowo zapisuj metadane. | Odtwórz panel i zaproponuj dostępne akcje. Domyślne dla agentów AI. |
| `AutoResume` | Jak `Persistent`. | Przy starcie runtime wznów tylko wcześniej zatwierdzoną operację obsługiwaną przez adapter (§9.2). |
| `Checkpointed` | Jak `Persistent`, zapisuj referencję do ostatniego ukończonego checkpointu. | Zaproponuj kontynuację po weryfikacji checkpointu przez aplikację. |

**Ponowne podłączenie.** Właściciel sesji stale czyta PTY i aktualizuje emulator VT również bez GUI. Utrzymuje ostatni rozmiar, ekran główny i alternatywny, pozycję kursora, style, tryby wejścia i ograniczony scrollback. Wolny lub odłączony widok nie może zatrzymać odczytu PTY. Po uwierzytelnieniu klient dostaje stan ekranu dla konkretnej generacji i numeru sekwencji, następnie tylko nowsze zmiany. Luka w buforze wymusza ponowną synchronizację ekranu. UI sygnalizuje uciętą historię.

**Odtwarzanie workspace.** Broker sprawdza `SessionId`, właściciela i generację. Do żywej sesji podłącza widok bez uruchamiania drugiego procesu. Gdy właściciel jest nieosiągalny, pokazuje `Unknown` i blokuje automatyczny start zastępczy. Po potwierdzonej utracie procesu oznacza przerwaną pracę jako `Interrupted`. Celowo zamknięte i zakończone sesje pozostają zakończone. Nowe uruchomienie tworzy kolejną generację, unieważniając stare uchwyty. Migawka przechowuje opis przestrzeni roboczej. Odzyskanie stanu obliczeń wymaga mechanizmu wznowienia w aplikacji.

**Dostęp z innego urządzenia (R10).** Po jawnej autoryzacji zdalny klient może obserwować sesję i poprosić o przejęcie wejścia. Właściciel, procesy i limity pozostają na źródłowym hoście. Utrata połączenia odłącza klienta zgodnie z polityką sesji.

<a id="5-transport-i-bezpieczenstwo-ipc"></a>
## 5. Transport i bezpieczeństwo IPC

### 5.1. Control Plane: bazować na ModuleApps

Zachować istniejące IQuery/ICommand/IEvent, typowane kontrakty, deadline, correlation ID, bounded admission i stabilne kody błędów. Registry ma rozwiązywać logiczną operację do właściciela, instancji lub sesji, nie twardo kodować PID. Wiadomości sterujące są względnie małe. In-process może zachować semantykę copy z ModuleApps; opcjonalny szybszy typed path wymaga osobnego ADR, benchmarku i testu zachowania niemutowalności.

Propozycja semantyki envelope (rozszerzenie istniejącego TransportEnvelope, nie drugi niezależny bus):

```json
{
  "protocol": 1,
  "operation": "al.terminal.resize@1",
  "correlationId": "request-id",
  "target": {
    "moduleId": "al.terminal",
    "sessionId": "session-guid",
    "generation": 1
  },
  "deadlineUnixMs": 1797588000000,
  "payload": { "rows": 40, "columns": 120 }
}
```

Source identity ustala host na podstawie uwierzytelnionego połączenia; caller nie może nadawać sobie tożsamości przez pole JSON. Deadline ma ograniczony zakres i monotoniczną egzekucję w procesie. Odpowiedź: success z typowanym wynikiem lub kod błędu; bez wycieku stack trace ani sekretów do niezaufanego klienta.

### 5.2. Data Plane: osobny kontrakt strumienia

```csharp
public interface IByteStream
{
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct);
    ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct);
    ValueTask CompleteAsync(CancellationToken ct);
}
```

Data plane jest pełnodupleksowy dla PTY, a kierunek dla plików lub obrazu może być jednokierunkowy. Otwierany przez autoryzowaną kontrolną operację `stream.open`, powiązany z session ID, generacją, konkretnym odbiorcą i krótkotrwałą możliwością dostępu. In-process może używać PipeReader/PipeWriter; out-of-process używa named pipe / UDS z binarnym framingiem. Nie ma REST call dla każdego znaku.

- Protokół ramek: typ strumienia, identyfikator/sequence tam, gdzie potrzebny, długość, payload, opcjonalne flags. Zdefiniować endian i wersje, rozmiar maksymalny przed alokacją.
- Tekst PTY: transportuje oryginalne uporządkowane bajty; decoder radzi sobie z sekwencją podzieloną między bufory. Nie wyrzucać dowolnych bajtów – uszkadza to stan terminala.
- Sterowanie i krytyczne odpowiedzi mają niezależną kolejkę/połączenie; dużym strumieniem nie blokować resize/stop.
- Backpressure: ograniczyć pamięć per sesja oraz globalnie, spowalniać producenta zgodnie z kontraktem. Dla detachment utrzymuj ograniczony scrollback lub jawne nagrywanie; nie zapewniaj nieograniczonej historii.
- RDP: dostosować strategię do dekodera i różnicowych ramek; można pomijać nieaktualne gotowe klatki renderowania, lecz nie arbitralne dane protokołu.
- Transfer plików: chunked read/write, cancellation, progress, opcjonalny resume wspierany przez protokół, kontrola ścieżek, limity transferu.
- Shared memory tylko po pomiarze potrzeby i osobnym threat modelu. Najpierw proste, ograniczone kanały binarne.

### 5.3. Uprawnienia i niezawodność połączeń

- Windows: pipe ACL dla właściwego użytkownika/procesu; Unix: prywatny katalog i uprawnienia socketa. Nie publikować control/admin TCP na sieć publiczną.
- Identyfikacja peerów w granicach możliwości OS, krótkotrwałe per-worker credentials/nonce i kontrola uprawnień każdej operacji. Sam fingerprint release i numer node nie stanowią uwierzytelnienia.
- Auth handshake przed wysyłaniem wrażliwych metadanych. Weryfikuj protocol major/minor, module ID, capabilities, schema IDs, wersję negocjacji i maksymalne wielkości.
- Ochrona: length limits, schema validation, timeouts, cancel, queue capacity, limiting rate, fuzz parsera, poprawne zamykanie połówek połączenia.
- Retry: zapytania bez skutków ubocznych mogą być ponawiane na zdrowym peerze zgodnie z limitem. Nie ponawiać klawiszy, transferu, start/stop sesji, wysyłania promptu ani zmiany uprawnień bez odpowiedniego protokołu deduplikacji.
- Restart workera zmienia generation; stary handle i stary token są nieważne. UI pokazuje disconnected/failed, zamiast fałszywie przywróconej sesji.

<a id="6-unified-capability-registry-oraz-rozszerzenia"></a>
## 6. Unified Capability Registry oraz rozszerzenia

### 6.1. Jedno źródło semantyki

GUI, Command Palette, ALC, NLP, CLI i MCP operują na wspólnej deklaracji capabilities, tej samej walidacji typów oraz autoryzacji. Każdy command mapowany jest do wersjonowanej operacji w ModuleApps. Rejestr pełni rolę indeksu publicznego API, a nie odrębnego transportu.

Capability types: Command, Query, Property (read/write lub read-only), Event, SessionProvider, ViewProvider, SettingsSchema, DiscoveryProvider, ResourceProvider i optional Panel/MenuContribution.

```csharp
public interface ICapabilityDescriptor
{
    string Id { get; }         // terminal.style.font.size
    string Operation { get; }  // al.terminal.font.set@1
    string DisplayName { get; }
    string Description { get; }
    string Permission { get; }
    CapabilityKind Kind { get; }
    string SchemaId { get; }
}
```

Descriptor dodatkowo zawiera typy argumentów i rezultatów, walidatory min/max, jednostki, enum, przykłady, scope, idempotency, confirmation policy oraz informację, czy może być eksponowany do AI. Descriptor nie może sam nadać uprawnień ani zmienić efektu danej operacji.

### 6.2. Registry oraz generowanie

Dla built-in modules Roslyn incremental source generator odczytuje zdefiniowane atrybuty/metadane w trakcie kompilacji, weryfikuje powtarzające się nazwy i typy, emituje typed dispatcher/fabryki, JsonSerializerContext, schema JSON i indeks autocomplete. W AOT nie robić skanowania assemblies podczas startu. Runtime przyjmuje również zewnętrzne, zwalidowane manifesty danych. 

Przykład deklaracji projektowej:

```csharp
[AlNamespace("terminal.style.font")]
public sealed class FontSettings
{
    [AlProperty("family", Default = "Cascadia Code")]
    public string Family { get; set; } = "Cascadia Code";

    [AlProperty("size", Min = 6, Max = 72)]
    public int Size { get; set; } = 14;

    [AlCommand("reset", Permission = "terminal.style.write")]
    public void Reset() { Family = "Cascadia Code"; Size = 14; }
}
```

Wygenerowany sposób wykonania powinien korzystać z jawnego scope i DI; obiekt w przykładzie nie uprawnia do zmieniania dowolnego obiektu w pamięci. Parser nie interpretuje rzeczywistych C# property names poza publicznym registry. Metadane external pluginów nie mogą zawierać dowolnego kodu do wykonania przez hosta.

### 6.3. Trzy typy rozszerzeń

| Typ | Kompilacja | Standard rozwoju |
|---|---|---|
| Built-in trusted | Skompilowane i zlinkowane z AOT hostem | Referencja projektu/NuGet, generowane rejestry |
| External worker | Osobny EXE AOT/JIT/Rust/C/C++/inny | Manifest + handshake + IPC, niezależny release |
| Native library | DLL/SO/dylib z udokumentowanym C ABI | Opcjonalne zaufane native interop; jawne funkcje init/shutdown i ownership |

Wbudowane nie muszą oznaczać ciągłego uruchamiania. Plugin rozpoznany i zainstalowany może pozostać dormant. Dynamiczne importowanie zarządzanej DLL z kodem pluginu do AOT hosta nie jest wymagane ani wspierane. Zarządzany legacy plugin może działać we własnym JIT workerze.

### 6.4. Manifest rozszerzenia (projekt kontraktu v1)

```json
{
  "manifestVersion": 1,
  "id": "al.ssh",
  "name": "SSH",
  "version": "0.1.0",
  "hostApi": ">=1.0 <2.0",
  "protocol": { "major": 1, "minor": 0 },
  "entrypoints": {
    "win-x64": "bin/win-x64/AL.SSH.exe",
    "linux-x64": "bin/linux-x64/AL.SSH"
  },
  "placement": {
    "preferred": "shared-worker",
    "activation": "on-demand",
    "stateless": false
  },
  "capabilities": [
    { "id": "ssh.connect", "kind": "command",
      "operation": "al.ssh.connect@1", "schema": "schemas/connect.json",
      "permission": "network.connect", "aiExposure": "confirm" },
    { "id": "ssh.session", "kind": "session-provider" },
    { "id": "ssh.status", "kind": "query", "permission": "ssh.read" }
  ],
  "requestedPermissions": ["network.connect", "credentials.reference"],
  "dependencies": []
}
```

Manifest paths są względne do katalogu zaufanego pakietu; zakazać traversal poza katalog, kontrolować linki, identyfikatory i dostępne platformy. Wersja schematu i wire protocol oddzielna od marketingowej wersji produktu. Deklarowane permissions są wnioskami – użytkownik/admin grantuje dozwolone capabilities. Nigdy nie traktuj podpisu lub checksum jako obietnicy bezpiecznego zachowania.

### 6.5. UI pluginów

Zdalny proces nie może zwracać żywych kontrolek Avalonia ani XAML do swobodnej interpretacji. Built-in trusted extension może mieć skompilowany ViewFactory. External extension może udostępnić ograniczony model deklaratywny: panel typu terminal, transfer table, inspector, settings form, RDP surface; host renderuje wspierane typy i przekazuje tylko udokumentowane akcje. Rozbudowany niestandardowy natywny UI wymaga zaufanego, skompilowanego komponentu lub odrębnego okna z osobnym protokołem integracji; nie zakładać przenośnego embed dowolnego HWND.

### 6.6. Instalacja, wersje, self-hosting

W MVP: instalacja lokalnego pakietu, manifest, jawna aktywacja, remove/disable, katalog użytkownika, brak marketplace. Pakiety wersjonowane i atomowo wybierane; weryfikacja SHA-256 jest kontrolą integralności, nie pochodzenia. Publiczny marketplace i aktualizacje wymagają podpisów, modelu zaufanych wydawców, sprawdzenia licencji, testów rollback i polityki CVE. Unikaj uruchamiania dowolnego skryptu instalacyjnego przez automat discovery/NLP.

<a id="7-al-command-language--alc"></a>
## 7. AL Command Language – ALC

### 7.1. Cele i składnia

ALC jest małym, deklaratywnym językiem publicznych właściwości, wywołań i automatyzacji. Interfejs nawiązuje do object notation C#; NIE jest C#, JavaScript ani powłoką OS. Przykładowy język:

```javascript
terminal.style.font.family = "Cascadia Code"
terminal.style.font.size = 16
terminal.style.theme = "Midnight"
terminal.style.opacity = 0.95
terminal.split.vertical()
terminal.tab.new(profile: "PowerShell")

agents.discover()
agents.list()
agents.start("codex", workspace: "NERVE")
resources.global.cpu.limit = 70%
resources.global.memory.limit = 96GiB
resources.domain("research").cpu.limit = 40%

ssh.connect("lab01")
rdp.connect("workstation")
sftp.connect("storage")
workspace.save("Research")
workspace.restore("Research")
workspace.snapshot("before-refactoring")
workspace.snapshots.list()
workspace.autosave.interval = 30s
workspace.history.retention = 30d
sessions.list()
sessions.detached()
sessions("codex-01").policy = Persistent
sessions("codex-01").detach()
sessions("codex-01").attach()
sessions("codex-01").resume()
extensions.list()
```

W v1 używamy jawnych typów Quantity (procent, pamięć, czas itp.). `GB` oznacza dziesiętne 10^9 bajtów, `GiB` oznacza 2^30; nie mieszać jednostek w UI ani w telemetrii. Procent CPU jest zawsze procentem całej logicznej pojemności CPU danego hosta, nie procentem parent limitu, chyba że operand jawnie określa inny scope. W przykładach UI skróty GB/MB oznaczają wartości wyświetlane, a pomiary w specyfikacji rozróżniają jednostki.

### 7.2. Minimalna gramatyka v0.1

```ebnf
program    = [ statement, { separator, statement }, [ separator ] ] ;
separator  = NEWLINE | ";" ;
statement  = assignment | expression ;
assignment = path, "=", value ;
expression = path ;
path       = identifier, [ arguments ], { ".", identifier, [ arguments ] } ;
arguments  = "(", [ argument, { ",", argument } ], ")" ;
argument   = [ identifier, ":" ], value ;
value      = string | number | quantity | boolean | null | enum ;
quantity   = number, unit ;
unit       = "%" | "B" | "KB" | "MB" | "GB" | "KiB" | "MiB" | "GiB"
           | "ms" | "s" | "min" | "h" ; | "d"
boolean    = "true" | "false" ;
null       = "null" ;
identifier = letter_or_underscore, { letter_digit_or_underscore } ;
```

Czytanie właściwości: `terminal.style.font.size`; ustawienie: `terminal.style.font.size = 16`; metadata rozstrzyga, czy member jest właściwością, funkcją, selector-em czy namespace. Wywołanie `resources.domain("research")` jest determinizowanym, niemodyfikującym selektorem; nie dowolnym kodem.

Koniec wejścia zamyka ostatnią instrukcję. Jednostka `d` oznacza 24 godziny. `sessions("codex-01")` wymaga jednoznacznego identyfikatora lub aliasu w aktywnym workspace. `detach()` odłącza bieżący widok, `attach()` wymaga żywej sesji, a `resume()` korzysta z mechanizmu adaptera (§9.2). `restore()` odtwarza układ według §4.6. Przykładowe czasy zapisu i retencji są ustawieniami użytkownika.

Lexer: UTF-8/UTF-16 poprawne string literals z escapingiem, invariant-culture liczby, jawne komunikaty o błędach z zakresami źródła, limity tokenów/długości/AST. Parser buduje AST, resolver wiąże tylko znane capabilities i sprawdza typy/arity/permissions, planner tworzy typed invocation, dispatcher wykonuje.

Nie ma implicit shell execution, arbitrary evaluation, importu DLL, dostępu do plików, pętli, funkcji użytkownika ani `eval` w MVP. Więcej funkcji tylko po konkretnym uzasadnieniu.

### 7.3. Scope i kontrola efektów

- `terminal.style.font.size` domyślnie działa na aktywny widok/aktywny profil; UI pokazuje scope. Wersja jawna: `views("pane-1").style.font.size = 16`, `profiles("PowerShell").style.font.size = 15`.
- `resources.domain("research")` wybiera konkretną domenę. Nie zastępuj nieznanego targetu przez globalny.
- Zmiana property: walidacja → autoryzacja → przygotowanie transakcji → wykonanie → odczyt stanu faktycznego → event. Nie raportować sukcesu przy nieskutecznym zastosowaniu.
- Preview/dry-run dla zmian zewnętrznych lub wielu targetów. Atomic config writes dla zmian ustawień; operacji z nieodwracalnym efektem (proces, transfer, sieć) nie przedstawiać jako transakcji rollbackable.
- Błędy: `unknown_capability`, `invalid_argument`, `scope_required`, `permission_denied`, `confirmation_required`, `unsupported_on_host`, `resource_limit_unavailable`, `not_found`, `busy`, `timeout`. Diagnostyka wskazuje miejsce problemu i dopuszczalne wartości.

### 7.4. Autocomplete i Command Palette

Registry tworzy trie/indeks prefixów namespace oraz wyszukiwanie fuzzy (nazwy, opisy, aliasy).

| Wpisany fragment | Podpowiedź kontekstowa |
|---|---|
| `terminal.` | style, split, tab |
| `terminal.style.f` | font |
| `terminal.style.font.` | family, size, weight, reset() |
| `terminal.style.font.family =` | dostępne fonty, string |
| `resources.global.cpu.limit =` | quantity percent, dozwolony zakres |
| `ssh.connect(` | znane profile i typy argumentów |

Podpowiedzi pokazują typ, opis, wartość bieżącą, default i scope; wstawianie Tab/Enter, strzałki, Esc bez wykonania. Dynamic values (fonty, profile, agenci, sesje) pochodzą z kontrolowanych lokalnych providerów. Nie uruchamiać modeli językowych ani nieznanych pluginów dla każdego naciśnięcia klawisza. Cache zależny od wersji rejestru; invalidacja na zmianę rozszerzeń.

Palette pozwala wyszukiwać tę samą operację po nazwie „Terminal: Set Font Size”; UI generuje parametry na podstawie schematu. Nie mnożyć niezależnych list poleceń, skrótów i API.

### 7.5. Pliki .al i reaktywne reguły (później)

Po v1 dopuścić ograniczone reguły zdarzeniowe, bez pełnego języka programowania:

```javascript
on system.idle(5min) {
    resources.domain("background").policy = "idle-burst"
}

on system.user.active {
    resources.domain("background").policy = "interactive"
}
```

Reguły event-driven mają debounce, cooldown, maksymalny czas wykonania, ochronę przed samowzbudzeniem, jawne permissions i log. Instalacja reguły oraz zmiana polityki są rejestrowane. Sprawdzać składnię bez wykonywania pliku. UI ma listę aktywnych reguł i awaryjne wyłączenie. Nie traktować tego przykładu jako wymaganego elementu MVP parsera.

<a id="8-resource-governor"></a>
## 8. Resource Governor

### 8.1. Resource Domains – niezależne od layoutu

Drzewo logiczne: root managed workloads → workspace/domain → session/process group. Każdy node ma ID, parent, policy, budget requested / effective / enforcement status, ownership transport, rzeczywistą telemetrię i stale monitorowany lifecycle. Należy odróżnić budżet samego hosta/modułu od budżetu procesów klientów uruchamianych przez ten moduł.

Przykładowa polityka, wartości wyłącznie ilustracyjne dla stacji 16 rdzeni / 128 GB RAM / RTX 3070 Ti:

```json
{
  "version": 1,
  "managedRoot": {
    "cpuPercentOfHost": 70,
    "memorySoftBytes": 85899345920,
    "memoryHardBytes": 103079215104
  },
  "domains": [
    { "id": "research", "cpuPercentOfHost": 40,
      "memoryHardBytes": 68719476736, "priority": "background" },
    { "id": "development", "cpuPercentOfHost": 30,
      "memoryHardBytes": 34359738368, "priority": "interactive" }
  ]
}
```

Root ogranicza łączną zarządzaną pracę, a nie dowolne procesy systemowe. 70% logicznej pojemności 16 rdzeni to ekwiwalent 11.2 rdzenia średniego czasu CPU; nie należy tego utożsamiać z affinity ani fizycznie zarezerwowanymi rdzeniami. Reszta nie jest gwarantowaną własnością użytkownika – zjadać ją mogą procesy poza AL. Host monitoruje system pressure i odpowiednio redukuje admission w ramach uprawnień.

### 8.2. Każdy limit ma jawny charakter

| Zasób | Hard | Soft / monitoring | Znaczenie |
|---|---|---|---|
| CPU | Windows Job CPU rate cap / Linux cgroup cpu.max jeśli dostępne | weights/priorities, profil adaptive | Cap nadzorowanych procesów, nie obietnica dokładnego instantaneous % z Task Managera. |
| RAM | Job commit limit / cgroup memory.max | working set/RSS, dostępna pamięć, memory.high na Linux | Windows hard limit pamięci zatwierdzonej i Linux cgroup usage mają różne znaczenie. Nie udawać identycznych metryk. |
| Procesy | Active process limit / pids.max | ostrzeżenia, admission | Ograniczyć runaway fan-out drzewa. |
| I/O | Tylko przy zweryfikowanym platform backend | obserwacja disk I/O, task throttling | Nie obiecywać uniwersalnego hard disk cap. |
| GPU | Tylko jeżeli sprzęt/sterownik oferuje zweryfikowaną izolację | GPU/VRAM usage, kolejka GPU jobs, cooperative allocation | RTX 3070 Ti nie jest traktowana jak sprzęt z gwarantowanym per-agent partitioning. |
| API / tokens | Admission przed własnym requestem, jeśli provider adapter posiada możliwość | raporty providerów, użytkownik ustala limity | Zewnętrzny CLI może sam używać API; AL nie może gwarantować nieznanego quota. |

Telemetry schema zawiera: metrykę, jednostkę, scope, source, timestamp, validity/staleness, requested value, effective value, enforcement mode (Hard/Soft/MonitorOnly/Unsupported). UI ma rozróżniać „limit zastosowany”, „monitorowany”, „brak wsparcia” i „nieznane”.

### 8.3. Windows-first implementacja

Użyć Job Objects w warstwie AL.Platform.Windows przez LibraryImport i SafeHandle. Tworzyć proces z poprawnym przypisaniem do Job **przed wykonaniem kodu użytkownika** (np. uruchomienie zawieszone, przypisanie, resume; zweryfikować łączny sposób tworzenia z ConPTY i aktualnymi API). Jeżeli przypisanie się nie uda, w profilu wymagającym hard limit nie uruchamiać niezabezpieczonego procesu – jawny błąd lub explicit best-effort accepted.

- Sprawdzić ograniczenia nested jobs, procesów już należących do jobów, uprawnienia, breakaway i stosowanie CPU limitów. Zaprojektować platformowy allocator tak, aby requested/parent/effective nie myliły zakresów. Współpracę globalnego i indywidualnych limitów w nested jobach potwierdzić testami.
- Zliczać potomków przez membership i uchwyty/notifications. Job nie obejmie automatycznie procesów uruchomionych poza jobem przez zewnętrzne usługi, broker systemowy, elevation lub w niedostępnej VM. Raportować ograniczenia, nie mylić z sandboxem.
- Job handle ownership i lifecycle zapobiegają ucieczce procesów przy zamknięciu UI. Jawnie rozdzielić keepalive session i kill‑on‑close policy. Testować exit hosta, worker crash i zamknięcie sesji.
- Zatrzymanie procesu: najpierw cooperative cancel/terminal signal, następnie graceful wait, a dopiero po polityce lub jawnej decyzji – zakończenie zarządzanej grupy. Nie uszkadzać zapisów plików; ostrzec o ryzyku utraty niezapisanej pracy.

### 8.4. Linux i macOS

Linux: cgroups v2, delegation np. przez systemd user scopes; sprawdzać dostępne controllers, uprawnienia i efektywne limity. Proces powinien wejść do grupy przed właściwą pracą (bez wyścigu uruchomienia workloadu). Odczyty cpu.stat/memory.current/pids.current, memory.high i memory.max jeśli dostępne, test SIGTERM/SIGKILL oraz sprzątania grup. Nie prosić bez potrzeby o root i nie przejmować cgroups innych aplikacji.

macOS: odrębny backend z jawnym capability matrix. Nie obiecywać parytetu Windows/Linux hard cap; monitorowanie, priorytet i admission mogą stanowić tryb best-effort. WSL i połączenia SSH: limit procesów lokalnych nie oznacza limitu remote workloadu; potrzebny backend w danym środowisku.

### 8.5. Polityki

- Hard: egzekwowany przez OS cap; jeżeli niedostępny, fail closed, chyba że użytkownik jawnie wybrał oznaczony best-effort.
- Adaptive: korzysta z rzeczywistych limitów, presji systemu i aktywności użytkownika; wartości dynamicznie w zakresie zadeklarowanego max. Nigdy nie przekracza nadrzędnego hard limitu.
- Idle burst: wyższy przydział w czasie bezczynności, zachowuje hard max oraz explicit opt-in. Nie wymuszać pełnej mocy bez zgody.
- Monitor only: telemetria, priorytet i ostrzeżenia, bez twierdzenia o twardym cap.
- Emergency: jawna akcja Pause Admission / Stop Domain / Stop All Managed Work. Nie kończyć arbitralnych procesów spoza drzewa AL. Jeżeli wstrzymanie żywego procesu jest niedostępne lub ryzykowne, wstrzymać nowe zadania; nie udawać systemowej pauzy.

### 8.6. Algorytm admission i skalowania

1. Oblicz efektywny limit domeny z parent constraints i host capability matrix.
2. Pobierz świeżą telemetrię oraz sumy aktywnych reservation; jeżeli dane są przeterminowane, zachowawczo odmów nowego intensywnego workera.
3. Oceń nową pracę (memory estimate, CPU weight, deadline, GPU requirement). Reservation to przewidywany budżet, nie pomiar.
4. Zatwierdź lub zakolejkuj pod ograniczeniami root/domain. Zarezerwuj atomowo pojemność przed uruchomieniem.
5. Uruchom w przygotowanym containment; zweryfikuj rzeczywisty limit i membership; uwolnij reservation w przypadku błędu.
6. Skaluj w górę po trwałym obciążeniu kolejki i dostępnych zasobach; dodawaj jedną/niewielką liczbę instancji na decyzję.
7. Stosuj hysteresis, cooldown, min/max replica, jawny deadline i bounded queue. Unikaj cyklicznego resize przy krótkich skokach CPU.
8. Scale down tylko idle/drained workery; nie zmieniaj właściciela żywej stanowej sesji.
9. W przypadku nacisku pamięci: najpierw nie przyjmuj nowych prac, potem cooperative reclaim/ograniczenie soft limitu; hard limit OS może spowodować błąd alokacji, reclaim lub OOM kill. Nie obiecywać łagodnego zachowania dowolnego programu przy hard cap.

### 8.7. Telemetria i UI

Źródła statystyk: OS accounting grup procesów, procesy z identyfikacją startu/uchwytu, opcjonalne GPU backendy, counters ModuleApps. CPU percent liczony ze zmiany CPU time / monotonic wall time / logical capacity; korekta przy zmianie liczby dostępnych procesorów. Raportować także actual working set/PSS/private commit oddzielnie. Nie sumować różnych miar jako jednej wartości „RAM”.

Próbkowanie adaptacyjne: np. 1 Hz przy normalnym widoku, niższe bez widoku, bounded burst do diagnozy. Telemetria nie jest pętlą aktualizującą tysiące elementów UI per second. Limity nie zależą od częstotliwości monitora – są egzekwowane przez backend systemowy. 

<a id="9-ai-first-discovery-adapters-nlp-i-mcp"></a>
## 9. AI-first: discovery, adapters, NLP i MCP

### 9.1. Universal Agent Discovery

Nie instalować żadnego agenta automatycznie. Celem jest szeroka wykrywalność istniejących CLI, nie gwarancja skanu całego systemu plików. Rozszerzalny rejestr sygnatur opisuje: provider ID, znane executable names, host environments, uprawnienia, package hints, version probe policy, capabilities, możliwe argumenty startu i adapter version.

Pierwsza lista wspieranych przykładów (nie wyczerpująca): Claude Code, OpenAI Codex, Gemini CLI, Qwen Code, GitHub Copilot CLI, OpenCode, Aider. Nazwy poleceń, sposób instalacji i dostępne argumenty zależą od wersji; sprawdzić w oficjalnych dokumentacjach przed napisaniem adaptera. Local runners, własne bat/sh scripts oraz kolejne CLI można zarejestrować manifestem.

Discovery pipeline:
1. Wczytaj cache wcześniej zaakceptowanych ścieżek. Weryfikuj, czy plik istnieje i czy jego tożsamość/metadane nie zmieniły się.
2. Przejdź `PATH` i PATHEXT, znane katalogi aplikacji użytkownika, ślady package managers (npm, bun, pipx, Cargo, WinGet), lokalne znane manifesty projektów. Ograniczony skan, bez rekursji całego dysku.
3. Dla każdej instalacji zachowaj canonical path, display name, host environment, źródło dowodu, wersję jeśli dostępna, status (detected/unverified/unavailable), zaufanie i date.
4. WSL/remote to oddzielne inventory; skanuj tylko wybrane dystrybucje/hosty po zgodzie. Instalacje systemu Windows i WSL nie są tym samym rekordem.
5. Aliasy, shell functions i wrappers mogą wymagać jawnej rejestracji lub kontrolowanego odczytu. Nie uruchamiaj nieznanych skryptów konfiguracyjnych ani binariów w procesie discovery.
6. Opcjonalne `--version` tylko dla zweryfikowanego providera, w ograniczonym subprocessie, bez ujawniania sekretów, z timeoutem i maksymalnym outputem. Nie uruchamiaj probe bez zaufania.
7. Deduplikuj instalacje według ścieżki, providera i środowiska; wersje side-by-side zachowaj odrębnie.
8. Załóż profil domyślny: cwd/workspace, argument template, variable allowlist, standard resource domain, trust state, capability status. Nie przyznawaj agentowi większych uprawnień niż ma użytkownik.
9. Rescan on demand, cache invalidation po zmianach PATH/instalacji; nie odpytywać package managers bez przerwy.

```csharp
public interface IAgentProvider
{
    string Id { get; }
    Task<IReadOnlyList<AgentInstallation>> DiscoverAsync(CancellationToken ct);
    Task<AgentCapabilities> DescribeAsync(AgentInstallation installation, CancellationToken ct);
    Task<SessionInfo> StartAsync(AgentLaunchProfile profile, CancellationToken ct);
}
```

Dla GenericCLI używamy wyłącznie terminala i telemetry process tree. Adapter umożliwia integrację z query state, transcript events, structured status i token usage tylko, gdy prawdziwy CLI udostępnia publiczny mechanizm; bez spekulacyjnych parsowań i fałszywych deklaracji.

### 9.2. Smart Sessions / agent status

Status sesji: running, exited, resource-throttled (na podstawie obserwowalnych sygnałów), waiting/paused tylko jeśli znane, unknown w pozostałych przypadkach. Nie wnioskować, że agent „myśli” lub „zakończył zadanie” tylko dlatego, że CPU jest chwilowo niskie.

Każda sesja posiada profil providera, project path, resource domain, lifecycle owner, task reference, transcript policy, model info i usage tylko jeśli udostępnia je integracja. AL nie musi przechowywać całych rozmów. Domyślna prywatność: lokalna, ograniczona historia; osobne zgody na eksport lub wysyłanie do wybranego modelu.

Adapter deklaruje oddzielnie możliwość wznowienia rozmowy i kontynuacji zadania z checkpointu. Zapisuje wersję integracji, identyfikator rozmowy lub referencję do checkpointu, projekt, opcjonalną gałąź Git i ostatni potwierdzony status. Przed startem sprawdza zgodność CLI, konta, projektu, aktualnych uprawnień i budżetu. Zmiana kontekstu lub brak wsparcia wymaga decyzji użytkownika. GenericCLI oferuje otwarcie nowej powłoki w zatwierdzonym katalogu.

Wznowienie rozmowy przywraca kontekst. Ponowienie polecenia lub operacji z efektem zewnętrznym wymaga osobnej decyzji. Broker atomowo rezerwuje próbę wznowienia dla danej generacji. Po awarii w trakcie startu uzgadnia wynik z właścicielem. Przy nieznanym wyniku wstrzymuje ponowienie. Historia terminala nigdy nie stanowi kolejki poleceń.

### 9.3. Ask AL

NLP jest opcjonalnym adapterem do istniejącego modelu/API/CLI. Nie utrzymuje modelu w RAM na stałe. Kontroler daje modelowi aktualne metadane dozwolonych capabilities oraz minimalny, zredagowany kontekst sesji. Model zwraca strukturalny plan z operation ID i argumentami, a nie polecenie do bezpośredniego wykonania w OS. Nie przekazuj całej historii, sekretów, stderr z tokenami ani danych repozytorium bez wyraźnej potrzeby i uprawnienia.

```mermaid
flowchart LR
    INPUT["Natural Language"] --> PLAN["Model proposes structured operations"]
    PLAN --> VALIDATE["Schema / permissions / scope / limits"]
    VALIDATE --> PREVIEW["Preview or confirmation"]
    PREVIEW --> EXEC["ModuleApps dispatcher"]
    EXEC --> AUDIT["Actual result + event log"]
```

Przykład:
- User: „Ogranicz wszystkie agenty badawcze do 40% CPU”.
- Plan: `resources.domain.cpu.limit.set@1`, target research, value 40% host CPU.
- Validator potwierdza, że domena istnieje, backend cap jest dostępny i użytkownik może modyfikować ten scope.
- Preview: root 70% → research 40%, reszta zgodnie z polityką. Brak podniesienia limitu globalnego.
- Wynik: effective value i enforcement status, nie obietnica modelu.

Jeśli intencja jest niejednoznaczna (np. „pozamykaj wszystkie programy”), zapytaj o scope. Potwierdzenia niezbędne: force terminate, niszczenie danych, połączenie z nowym hostem, instalacja rozszerzeń, wysyłanie danych do chmury, zwiększanie uprawnień, przekraczanie budżetu. Zaufany użytkownik może skonfigurować mało ryzykowne recurring policies, ale AI nie może samo przyznać sobie tej zgody. Tekst z PTY, plików i remote hosta traktuj jako nieufne dane, nie instrukcje sterujące; nie pozwalaj im przeskoczyć z TERMINAL do COMMANDS.

### 9.4. MCP

AL udostępnia lokalny MCP server dla wybranych agentów. Preferowana stdio integracja per-agent i wiązanie z jego session ID; opcjonalny lokalny broker IPC. Każde narzędzie jest generowane lub adaptowane z Capability Registry i polityki ekspozycji. Nie eksportuj wszystkich host capabilities.

Przykładowe narzędzia:
- `al_resources_get_available` – odczyt widocznego budżetu i efektywnych limitów.
- `al_session_get_budget` – budżet bieżącej sesji.
- `al_session_request_budget` – prośba o zmianę, nie samodzielny grant.
- `al_tasks_enqueue` – kolejka zgodnie z polityką i walidacją pracy.
- `al_agents_list` – tylko dozwolony zakres informacji; bez kluczy API, prywatnych konfiguracji.
- `al_workspace_get_context` – minimalne metadane projektu, bez niejawnego odczytu wszystkich plików.

Zewnętrzny CLI bez MCP nadal może pracować w sesji pod nadzorem Governor. MCP nie zastępuje OS containment. Wybór konkretnego C# MCP SDK po sprawdzeniu wersji protokołu, interoperacyjności i AOT; dopuszczalny osobny worker JIT.

<a id="10-polaczenia-zdalne-i-rozszerzenia-lab"></a>
## 10. Połączenia zdalne i rozszerzenia LAB

### 10.1. Profile połączeń

```csharp
public interface IConnectionProvider
{
    string Scheme { get; }
    ValueTask<SessionInfo> ConnectAsync(ConnectionProfile profile, CancellationToken ct);
    ValueTask DisconnectAsync(SessionId session, CancellationToken ct);
}
```

Profile: provider, server address/port, host identity/trust reference, credential reference, display name, resource domain, timeout, reconnection policy, approved options. Moduły dostarczają model sesji, adapter data plane i typ widoku.

| Moduł | Dane | Dodatkowe wymagania |
|---|---|---|
| AL.SSH | Strumień terminalowy | Host key verification, SSH agent/key management, bez ukrytych przekierowań. |
| AL.SFTP | Transfer przez SSH | Weryfikacja host key, bezpieczne ścieżki, progress, resume jeśli wspierane. |
| AL.FTPS | FTP over TLS | Weryfikacja certyfikatu, explicit/implicit typ; nigdy domyślnie accept-all. |
| AL.FTP | Plaintext FTP | Opcjonalne legacy; ostrzeżenie i świadoma zgoda; nie przesyłaj wrażliwych sekretów niezabezpieczonym kanałem. |
| AL.RDP | Pulpit, input, opcjonalne kanały | NLA/TLS zgodnie z backendem, user trust, clipboard/file/device redirection jawne. |

Zdalny terminal korzysta z lokalnych zasobów w zakresie dekodowania/renderingu i komunikacji. Jeśli AL ma ograniczać CPU procesu na serwerze, potrzeba jawnej instalacji/konfiguracji Remote Governor, uprawnień i platformowej obsługi zdalnej. Standardowe SSH nie daje samodzielnie kontroli całej maszyny.

### 10.2. AL.LAB – most do PULSE

PULSE jest oddzielnym produktem badawczym. AL odpowiada za wykonanie zadań i sesje, nie za ich znaczenie naukowe. LAB jest opcjonalnym external extension, a nie częścią minimalnego Core.

```mermaid
flowchart TD
    PULSE["PULSE: lab, experiments, findings, LINKZ integration"] <-->|"versioned local IPC/API"| LAB["AL.LAB adapter"]
    LAB --> REG["AL Capability Registry"]
    LAB --> SESS["AL Session / Work Item manager"]
    SESS --> GOV["Resource Governor"]
    SESS --> AGENT["Installed agent CLI / local or remote task"]
    AGENT --> LOG["Output and artifact references"]
    LOG --> LAB
```

| Odpowiedzialność | Właściciel |
|---|---|
| Research definition, labs, eksperymenty, finding graph | PULSE |
| Powiązania między projektami | LINKZ (zgodnie z projektem PULSE/LINKZ) |
| Agent discovery, terminal, worker lifetime, local resource budgets | AL |
| Kolejka zleconych zadań lokalnych, progress i cancellation | AL (na podstawie polityki) |
| Zlecanie badań i zarządzanie ich wynikami | PULSE |
| Mapowanie danych laboratoriów na sesje/domeny | AL.LAB |
| Rozproszone zlecanie obliczeń | PULSE / QUANTUM-LEAP; AL może być runtime node adapterem |
| Zarządzanie uprawnieniami hosta | AL Runtime, użytkownik |
| Transportowy framework | ModuleApps |

ALC:

```javascript
lab.list()
lab.open("SYNAPSE")
lab.resources.cpu.limit = 40%
lab.agents.start("claude")
lab.experiments.run("R07")
lab.experiments.status("R07")
lab.findings.sync()
```

`lab.experiments.run` deleguje intencję do PULSE (właściciela eksperymentu), odbiera zwalidowane zlecenie wykonania, alokuje domenę i tworzy sesję/work item. Nie uruchamia dowolnego polecenia z sieci. Work item zawiera stabilny LabId, ExperimentId, WorkItemId, revision, spec ref, plugin identity, approved workspace, approved command/profile ref, limits, timeout i expected output contract.

Protokół integracji: negotiate versions, list labs, work offer/request, admission result, progress, cancellation, completion, result references. Status musi być idempotentny po reconnect. Wyniki naukowe pozostają interpretowane i zatwierdzane w PULSE; AL przekazuje logi i referencje do artefaktów w ramach uprawnień. Pełne znajdowanie publicznych projektów/laboratoriów i research mining nie są implementowane w AL.

Tryb disconnected: zwykły terminal i lokalne sesje działają nadal; LAB pokazuje unavailable i nie tworzy fikcyjnych danych ani pracy z nieaktualnego zlecenia.

<a id="11-konfiguracja-bezpieczenstwo-i-trwalosc"></a>
## 11. Konfiguracja, bezpieczeństwo i trwałość

### 11.1. Warstwy ustawień

Fixed host safety policy > user global constraints > workspace constraints > profile defaults > session overrides, przy czym safety ceilings zawsze ograniczają żądanie końcowe. Style mogą mieć odrębne dziedziczenie global → theme → workspace → profile → view. Rozróżniać explicit override i inherited. Zmiany zapisujemy atomowo z wersją schematu i capability-aware migration.

Przykładowy katalog danych (nazwa zgodna z systemem, bez ścieżki wpisanej na sztywno):
- config/profiles.json, themes/, keybindings.json, workspaces/, policies/
- extensions/installed/<id>/<version>/manifest.json
- `state/sessions.db` (SQLite, metadane sesji i wersjonowane migawki workspace)
- logs/ (rotacja, limity, opt-in transcript)
- cache/discovery.json
- `state/history/` (opcjonalna historia terminala z osobnym limitem miejsca)

Secrets są poza katalogiem konfiguracyjnym w systemowym store; wpis `credentialRef` nie jest wartością hasła. Environment variables forwardowane per module allowlist; nie logować ich ani nie wysyłać do NLP. Import profilu wymaga walidacji; nie wykonuje skonfigurowanego procesu, dopóki użytkownik nie otworzy profilu.

### 11.2. Threat model

Chronimy: sterowanie hostem, prywatne projekty, credential refs, API tokens, historię rozmów, integralność zasobów i kontrolowanych procesów.

Model przeciwnika/awarii: złośliwe dane terminala/protokołu, uszkodzony lub niekompatybilny plugin, nieufne lokalne procesy, prompt injection w wyjściu, zdalny host, plugin próbujący przekroczyć zadeklarowane możliwości, nieautoryzowane wywołanie MCP, wyczerpanie zasobów.

- Capability ACL i allowlist per caller; admin/governor control odseparowany od zwykłego PTY. Root politykę może zmienić tylko właściwy użytkownik/admin.
- Managed plugins oznaczają zgodny format, niekoniecznie zaufany kod. Built-in native libraries i arbitrary external EXE z prawami użytkownika są odpowiednio zaufanym kodem. Potencjalnie nieufny kod wymaga odrębnego sandboxa/VM/restricted token/OS policy, której skuteczność musi być testowana.
- Resource limit ≠ sandbox; nie gwarantuje ochrony plików, sieci ani tajemnic. Nie obiecuj ochrony przed celowo złośliwym agentem sprawującym kontrolę nad kontem systemowym.
- Clipboard/link/open URL, połączenia, force kill, eksport, instalacja, przekazanie sekretu i podniesienie budżetu podlegają jasnym zasadom autoryzacji.
- Redaction telemetry i logs; nie wysyłać komend i transcriptów do zewnętrznych usług domyślnie. Rotacja i usuwanie danych, ustawienia retention, audit log selektywny i lokalny.
- Reconcile procesy przy starcie: nie ufać PID z pliku; weryfikować owner/instance token/admission. Nie adoptować ani kończyć przypadkowych systemowych procesów.
- Package release podpisany w przyszłości; build lockfile, scanning zależności, SBOM, licencje, security updates, rollback aplikacji z zachowaniem zgodności schematu danych.

### 11.3. Migawki i odzyskiwanie danych

Broker zapisuje układ po zmianach, okresowo podczas pracy oraz na żądanie. Użytkownik może nazwać migawkę i odtworzyć cały workspace lub pojedynczy panel. Odtworzenie starszego układu wymaga podglądu zmian i zachowuje aktywne sesje. Zamknięcie procesu wymaga osobnej akcji.

- Jedna transakcja SQLite zapisuje wersję schematu, czas, okna, drzewo paneli, aktywny widok, profile, znane katalogi robocze, powiązania z sesjami, polityki, domeny i referencje z §9.2. Przywracane limity podlegają bieżącym zasadom §11.1.
- Po przerwanym zapisie wybierz ostatnią kompletną, zgodną migawkę. Przy błędzie migracji zachowaj źródło i udostępnij diagnostykę. Brak miejsca lub błąd zapisu pokazuj wraz z czasem ostatniego udanego zapisu. Sesje działają dalej.
- Ogranicz liczbę, wiek i łączny rozmiar migawek. Zapewnij przegląd i usuwanie zapisów. Domyślnie pomijaj treść terminala, argumenty uruchomienia, środowisko i dane uwierzytelniające. Trwała historia ekranu wymaga osobnej zgody, ochrony kluczem użytkownika i limitu retencji. Wyświetlaj ją jako archiwum bez wykonywania sekwencji sterujących.

<a id="12-kod-zrodlowy-zaleznosci-i-podzial-repozytoriow"></a>
## 12. Kod źródłowy, zależności i podział repozytoriów

### 12.1. Proponowana solucja AL

```text
AL.slnx
global.json                       # pin toolchain
Directory.Build.props             # nullable, analyzers, warnings
Directory.Packages.props          # central versions
src/
  AL.Desktop/                     # Avalonia composition root
  AL.Runtime/                     # application runtime facade
  AL.Contracts/                   # stable wire DTOs and capability API
  AL.SDK/                         # extension developer API, no GUI
  AL.Generators/                  # Roslyn compile-time source generation
  AL.Cli/                         # local admin/user commands
extensions/
  AL.Terminal/                    # PTY provider; VT/render integration
  AL.Commands/                    # ALC parser, planner, palette model
  AL.Sessions/                    # concrete session lifecycle policies
  AL.Governor/                    # policy, quotas, resource domains
  AL.Discovery/                   # shell + CLI inventory services
  AL.Agents/                      # profiles and adapters
  AL.Workspaces/                  # layouts and project profiles
  AL.Mcp/                         # opt-in tool endpoint
  AL.Nlp/                         # model-neutral intent planner
  AL.Ssh/
  AL.Sftp/
  AL.Ftps/
  AL.Rdp/
  AL.Lab/
platform/
  AL.Platform.Abstractions/       # capability matrix and resource APIs
  AL.Platform.Windows/
  AL.Platform.Linux/
  AL.Platform.MacOS/
tests/
  Unit/
  Contracts/
  Integration/
  PublishedAot/
  TerminalReplay/
  ResourceContainment/
  ExtensionConformance/
  Ui/
benchmarks/
  Startup/
  Throughput/
  Streaming/
  ResourceProtection/
docs/
  architecture/
  adr/
  evidence/
  user-guide/
```

Nie tworzyć wszystkich pustych projektów pierwszego dnia. Struktura jest kierunkiem; dodawać projekt w iteracji, w której ma rzeczywiste responsibility i testy. Nazwa AL.Core może być użyta jako facade, ale nie powielać ModuleApps.Core ani budować drugiego kontenera DI / event bus.

### 12.2. Gdzie umieszczamy zmiany

| Obszar | ModuleApps (uniwersalne) | AL (produkt) |
|---|---|---|
| AOT | Typed dispatch, generated factories, serialization, AOT/Managed hosting compatibility | Właściwe runtime profiles oraz built-ins |
| Host | Headless composition, lifecycle i reusable process supervision | Desktop composition, user session policy |
| Transport | IPC contract, external worker handshake, opcjonalna stream abstraction | Protokół terminal/RDP/transfer, renderer |
| Scaling | Stateless placement, on-demand worker pools, hooks do admission | Resource-aware policy, OS governor, session ownership |
| Metadata | Generic capability descriptor/version/schema abstractions, jeśli przydatne poza AL | ALC, NLP, UI commands, theme properties |
| Resources | Uniwersalny resource budget interface/supervisor hooks | Windows/Linux/macOS enforcement adapter i polityka użytkownika |
| AI | Brak konieczności rozszerzania Core o AI | Agent discovery, MCP, adaptery, LAB integration |

ModuleApps ma rozwijać uniwersalne możliwości na podstawie realnego użycia AL, ale nie zna pojęć Claude, PTY, terminal font ani PULSE. Nie blokować postępów AL na wielkiej przebudowie frameworka. Najpierw wydzielić minimalny kompatybilny subset / adapter w osobnym branchu albo warstwie integracyjnej, wykazać testem użyteczność i dopiero podnieść stabilny kontrakt do ModuleApps.

### 12.3. Native AOT engineering checklist

- Pin SDK do 10 LTS i aktualnego patcha po release review; pin pakiety w central package management + lock.
- `IsAotCompatible=true` dla bibliotek kierowanych do AOT; `PublishAot=true` tylko na zweryfikowanych EXE.
- Wymagać analyzerów trimming/AOT w buildzie, nie tłumić szeroko IL warnings. Udokumentować wyjątki i root descriptors tylko gdy uzasadnione.
- Typed factories/rejestracje, source-generated serialization i interop, bez runtime Reflection.Emit. System.Text.Json schema contexts w assembly kontraktów lub generowanym assembly.
- Debug i normalne managed buildy do szybkiego developmentu; realne testy publish na każdym obsługiwanym RID. Natywne zależności (Skia, TLS, shim) pakować i audytować w release.
- External plugin JIT nie obniża gwarancji AOT hosta, jeśli są odseparowane i protokół nie zależy od CLR types. Każdy worker ujawnia swoją technologię i koszt resource-wise.

Przykład konfiguracji dla headless AOT executable:

```xml
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <PublishAot>true</PublishAot>
  <IsAotCompatible>true</IsAotCompatible>
  <Nullable>enable</Nullable>
  <EnableTrimAnalyzer>true</EnableTrimAnalyzer>
</PropertyGroup>
```

```powershell
dotnet restore --locked-mode
dotnet build AL.slnx -c Release
dotnet test AL.slnx -c Release
dotnet publish src/AL.Runtime/AL.Runtime.csproj -c Release -r win-x64
```

Powyższe polecenia są docelowym workflow po utworzeniu odpowiednich projektów i lockfile. Nie zostały uruchomione w ramach tworzenia specyfikacji.

### 12.4. Pilotaż ENTAGLE SoftwareGraph

AL’s Terminal jest produktem i projektem pilotażowym. Na rzeczywistych zadaniach AL rozpoznajemy problemy, porównujemy warianty, wdrażamy wybrane rozwiązania i mierzymy ich skutki. Wyniki zasilają rozwój SoftwareGraph, CodeGraph i ModuleApps w zakresie odpowiednim dla każdego projektu. Zaczynamy od powiązania R00 z wymaganiami SESS-01 i GOV-01–03 oraz przekazania pracy kolejnemu agentowi. Po pojawieniu się kodu adapter CodeGraph uzupełni te powiązania o symbole i sugerowane testy. Pilotaż można prowadzić równolegle z implementacją AL.

[Plan SoftwareGraph, audyt CodeGraph i kryteria decyzji o forku](docs/SOFTWAREGRAPH.md) obejmuje etapy SG00–SG11 oraz CG00–CG07. Status wdrożenia AL wynika z dowodów opisanych w §14.

### 12.5. SOLID w projekcie i przeglądzie kodu

Zasady obowiązują od pierwszego prototypu, również w adapterach, narzędziach, skryptach i testach. Dobieramy najprostszą konstrukcję, która rozdziela niezależne powody zmian.

| Zasada | Jak sprawdzamy ją w AL |
|---|---|
| SRP — pojedyncza odpowiedzialność | Broker koordynuje sesje. Właściciel PTY obsługuje terminal, magazyn migawek zapisuje stan, a governor egzekwuje budżety. Zmiana schematu SQLite powinna dotyczyć magazynu. |
| OCP — otwartość na rozszerzenia | Nowy adapter agenta można zarejestrować bez dopisywania wyjątków dla dostawcy w logice sesji. |
| LSP — podstawialność | Każdy provider spełnia gwarancje deklarowanego kontraktu. Wspólne testy sprawdzają zachowanie przy anulowaniu, błędzie i utracie właściciela. |
| ISP — segregacja interfejsów | Obserwator potrzebuje odczytu stanu. Sterowanie wejściem, kończenie sesji i zmiana limitów mają odrębne kontrakty i uprawnienia. |
| DIP — odwrócenie zależności | Logika sesji określa potrzebne operacje. Warstwa kompozycji dostarcza implementacje dla ConPTY, SQLite i Job Objects. |

Podczas przeglądu wskaż konkretną zmianę, która powinna pozostać lokalna, i sprawdź jej wpływ na zależności oraz testy. Jeden proces może mieścić wiele odpowiedzialności rozdzielonych w kodzie. Nowy interfejs lub projekt uzasadnij rzeczywistą granicą zachowania.

<a id="13-roadmap-krok-po-kroku"></a>
## 13. Roadmap krok po kroku

[Wspólny plan implementacji AL i ENTAGLE](docs/ROADMAP.md) wiąże poniższe kamienie milowe z pracami nad SoftwareGraph, audytem CodeGraph i pomiarami skuteczności agentów. Pierwsze zadania, właścicieli i oczekiwane dowody zawiera [karta IT-0001](docs/ROADMAP.md#start).

Ramy wydania: **R00–R04 – minimalny host i dowód kontroli zasobów**, **R05–R07 – pierwsze używalne wydanie AI-first**, **R08–R10 – rozbudowa ekosystemu**, **R11 – stabilizacja i skalowanie potwierdzone pomiarami**. Etapów nie zamyka sam fakt kompilacji, istnienia mockupu lub zgodności ze specyfikacją. Potrzeba testów opublikowanego artefaktu. Każdy etap aktualizuje ADR, test report, limitation matrix i instrukcję odtworzenia.

| Etap | Główny artefakt | Priorytet | Zależność |
|---|---|---:|---|
| R00 | AOT + ConPTY + Job Object + ponowne podłączenie | 10/10 | ModuleApps 0.3.0 |
| R01 | Niezależny AL.Runtime i Session Broker | 10/10 | R00 |
| R02 | Native Desktop / terminal session | 10/10 | R01 |
| R03 | Capability Registry, ALC, Palette | 10/10 | R01/R02 |
| R04 | Resource Domains, enforcement, session telemetry | 10/10 | R00/R01/R02 |
| R05 | Layout, profile, themes, SQLite i odzyskiwanie workspace | 10/10 | R02/R03/R04 |
| R06 | Agent Discovery, GenericCLI, adapters | 10/10 | R02/R04/R05 |
| R07 | External extensions, streams i management | 10/10 | R01/R03/R04 |
| R08 | MCP, Ask AL, ograniczone automatyzacje | 9/10 | R03/R04/R06/R07 |
| R09 | LAB integration z PULSE | 9/10 | R07/R08 + kontrakt PULSE |
| R10 | Zdalne podłączanie do AL, SSH, SFTP, FTPS, RDP + Linux | 8/10 | R05/R07 + platform spikes |
| R11 | Informowane pomiarami autoscaling, hardening, release | 10/10 | poprzednie wymagane etapy |

### R00 – dowody, które muszą powstać przed decyzją o pełnej implementacji

**Cel:** nie bazować na założeniu, że C# AOT + ModuleApps automatycznie jest szybkie i bezproblemowe.

1. Zamrozić odniesienie do ModuleApps 0.3.0 / commit zapisany w §2; odtworzyć bazowy build/tests w osobnym checkout. Zanotować toolchain i host OS. 
2. Zbudować minimalny AOT EXE z dwoma statycznie zarejestrowanymi modules (query i event), JSON source generation i bounded queue. Przeprowadzić publish + uruchomienie na Windows x64; porównać w managed build.
3. Testować ConPTY na prawdziwym PowerShell i syntetycznym TUI: input, output, resize, Ctrl+C, exit; porównać kandydatów VT pod kątem kompatybilności, licencji, kosztu implementacji i AOT.
4. W jednej sesji ConPTY uruchomić PowerShell pod kontrolą Job Object i syntetycznego potomka. Zmierzyć limity CPU i commit, wymusić utratę klienta podczas pracy i podłączyć nowego klienta. Potwierdzić ciągłość procesu, postęp licznika, działanie wejścia i sprzątanie drzewa po jawnym zakończeniu. W osobnej próbie wymusić błąd przypisania przed wykonaniem kodu użytkownika.
5. Zmierzyć przepływ małych commandów JSON i dużych binarnych strumieni; porównać single process z bezpośrednim named pipe. Test cancellation i ograniczonego bufora.
6. Zapis ADR: wybór VT engine, placement default, transport, wykonalność Windows job/ConPTY, stan AOT (pass albo fail z planem).

**Exit gate:** rzeczywisty publish AOT uruchamia się i przetwarza typed operation; ta sama interaktywna sesja przechodzi SESS-01 z limitami CPU i commit dla drzewa (GOV-01–03); błąd przypisania nie uruchamia niekontrolowanego zadania; wyniki i surowe logi trafiają do evidence. Jeżeli spike nie przejdzie, nie kontynuować na fikcyjnych danych ani nie zmieniać platformy bez ADR. Można dopuścić Managed worker z AOT hostem w uzasadnionym miejscu.

### R01 – minimalny runtime & ModuleApps adapter

1. Ustalić kontrakt module ID, descriptor, version, dependencies, declared requires/provides, lifecycle.
2. Dodać statyczny factory registry, typed dispatcher i JSON contexts. Zachować istniejący Managed hosting ModuleApps, bez łamania próbki Stockroom/NeoWatch.
3. Ustalić local IPC mode i session/instance IDs; stworzyć transport boundary z bounded queue, deadline, cancellation, typed error.
4. Uruchomić niezależny AL.Runtime z brokerem i dwoma modułami. Sprawdzić jednoczesny start klientów, wybór jednego właściciela, negocjację wersji i wyjście po zakończeniu pracy.
5. Testować zgodność zachowania local/IPC, cleanup, timeout niekooperującego handlera. Nie usuwać semantyki backpressure przy adaptacji.

**Exit gate:** headless AOT i managed działa na tej samej wersji kontraktów; testy istniejącego ModuleApps przechodzą lub zmiana nie jest jeszcze przeniesiona do upstream; diagnostyka runtime pokazuje realne modules i statuses; brak refleksyjnej ścieżki hot-path w AOT.

### R02 – prawdziwy desktop i terminal

1. Utworzyć Avalonia Desktop z własnym minimalistycznym layoutem, jedno okno i jeden pane.
2. Podłączyć terminal session provider i VT emulator zweryfikowany w R00, input/resize, encoding, cursor, scrollback limit.
3. Sprawdzić zamknięcie i awarię GUI, synchronizację ekranu VT, przejęcie wejścia i ponowne podłączenie po aktualizacji klienta (SESS-01/02).
4. Obsłużyć minimalny PowerShell i CMD na Windows plus dynamiczny wybór powłoki; degradacja jawna.
5. Batch UI render events, zbieraj frame timing; test output burst, keyboard latency i resize z interaktywnym CLI.

**Exit gate:** kompilacja Native AOT Desktop i test rzeczywistych sesji z interakcją. Bez WebView i bez AI modelu. Zamknięcie terminala realizuje zadeklarowaną politykę; po restarcie nie obiecuje odzyskania martwego procesu.

### R03 – Capability Registry / ALC v0.1

1. Zaimplementować descriptor ID, typy, quantities, permission, scope, registry.
2. Wygenerować w compile-time rejestr i przykładowe settings/commands dla Terminal.
3. Lexer/parser/AST/resolver/planner/dispatcher; walidacja błędów i read-only; limit wejścia i czasu.
4. Command Palette i osobny tryb Commands. Static metadata + dynamic suggestions; skróty konfigurowalne.
5. Powiązać font/style/split/new/close z realnym UI. Po każdej zmianie ta sama wartość widoczna w UI i ALC query.
6. Wygenerować JSON schema i dokumentację operations.

**Exit gate:** `terminal.style.font.size = 16` rzeczywiście zmienia rozmiar, potem query potwierdza wartość; autocomplete poprawnie działa dla prefixów, zakresów i enum; nieznane property i nieautoryzowana operacja nie wywołują shell execution.

### R04 – Resource Governor i domains

1. Model limitów, platform capability matrix, telemetry status/effective values.
2. Windows backend z R00, dodanie global/domain/session policy i atomowej admission. Budżet ustaw przed workloadem; brak gwarancji rzeczywistej rezerwy dla procesów spoza AL.
3. Powiąż containment z session owner, tree membership, lifecycle i cleanup. Test zwykłych potomków, child bursts, cancel/drain, crash i keepalive.
4. Wprowadź hard/soft/monitor modes, ostrzeżenia, bounded process count, politykę w przypadku braku wsparcia. Pamięć mierz jako jawne OS-specific metrics.
5. UI inspector i ALC, np. `resources.global.cpu.limit`, `resources.domain("research").cpu.limit`, `sessions("...").domain`.
6. Minimalny adaptive policy z hysteresis, aktywnością użytkownika (wyłącznie status idle/active; bez rejestrowania klawiatury) i naciskiem systemu. Testować na bezpiecznej syntetycznej pracy i bez aplikacji użytkownika narażonych na utratę danych.

**Exit gate:** multi-process workload pozostaje w zatwierdzonej domenie, CPU/commit limits mają potwierdzenie OS, te same wartości występują UI/ALC/telemetry. Brak cap jest jasno oznaczony. Próba startu bez containment w hard mode odmówiona. Zmiana budżetu nie wymaga modelu AI. Odłączenie GUI zachowuje limity i naliczanie zużycia całego drzewa.

### R05 – ergonomia terminala i odzyskiwanie workspace

1. Binary split tree i tabs, focus, resize, przeniesienie view, search i copy; poprawne ownership wielu view.
2. Profile i motywy, czcionki, kolory, opacity, keymap. Konfiguracja jawna z typed settings.
3. Wdrożyć migawki SQLite według §11.3, zapis automatyczny i ręczny, odtworzenie panelu lub workspace, migracje i retencję. Sprawdzić wersję AOT po restarcie Windows.
4. Inspector zasobów i menu sesji, tryby terminal/commands; uwzględnij accessibility/DPI/IME.
5. Crash recovery dla pliku konfiguracji i graceful shutdown (test nie zapisuje sekretów).

**Exit gate:** otwarcie kilku agent-ready sessions, split 2x2, zmiana motywu ALC, zapis/przywrócenie layoutu, poprawna kontrola session lifecycle. Przy wielu zakładkach UI pozostaje responsywne w teście obciążenia. Wymagane SESS-03/04.

### R06 – AI CLI discovery i agent launch

1. Implementacja discovery registry, source adapters i cache. Testy z syntetycznym PATH, wrappers, fałszywymi nazwami i kilkoma wersjami.
2. GenericCLI i profile; poprawne quoting, cwd, environment allowlist. Uruchom przez znany executable/argument list, nie sklejony shell string.
3. Target adapters dla zweryfikowanych CLI (np. Claude, Codex, Qwen, Gemini), z fallback GenericCLI; adapter opiera się na publicznej specyfikacji wersji.
4. UI discovery, new tab/dropdown, status instalacji i możliwość rejestracji manualnej.
5. Agent sessions przypisane do domeny, normalne PTY, limity, log i kontrola drzewa.
6. Udostępnić wznowienie według §9.2, pokazać dostępne akcje i powody odmowy. Zweryfikować SESS-05 dla każdego wspieranego adaptera.

**Exit gate:** wykrycie co najmniej kilku autentycznych dostępnych instalacji na maszynie testowej (lub reproducible fixture dla nieobecnych CLI), bez pobierania modeli i bez uruchamiania nieznanych plików. Dwa różne CLI działają w oddzielnych sesjach pod limitami, jeśli są dostępne; w innym przypadku uruchomić fixtures i wskazać brak live validation. User nie musi używać adaptera do ograniczenia zasobów.

### R07 – external extensions na żądanie

1. Manifest v1, schema validation, trusted install, external handshake, lifecycle capability check.
2. Jeden demonstracyjny plugin napisany i publikowany niezależnie (bez zarządzanej DLL ładowanej do AOT hosta).
3. Rejestruj capabilities z manifestu przed activation, autocomplete bez procesu; start/stop/disable/remove, health i uprawnienia.
4. Kontrolny transport umożliwia bezpieczne niezależne wersje. Dołącz binary stream oraz test backpressure/zakłócenia; nie duplikuj całego frameworka.
5. Przykładowy moduł stateless w dwóch placementach, oddzielny session provider, resource budget dla obu.
6. Crash pluginu nie kończy desktopu; stary handle traci ważność; restart i reconnect są jawne. Rozszerzenia negocjują wersje kontraktów wznowienia i odrzucają niezgodne referencje.

**Exit gate:** opublikowany Native AOT host dodaje osobne EXE bez rekompilacji, wyświetla jego komendy, może ograniczyć zasoby, obsługuje crash i wyłączenie. Nieudana autoryzacja nie uruchamia pluginu. To wymóg dla produkcyjnego systemu rozszerzeń, nie marketplace.

### R08 – MCP, NLP, automatyzacje

1. Zbudować MCP endpoint z minimalnym zestawem explicit allowed tools; wiązanie tożsamości z sesją.
2. Ask AL z providerem wybieranym przez użytkownika, structured plan generation, preview i consent.
3. Test prompt injection przez output CLI, ambiguity, attempts to enlarge own limits i nieautoryzowane tool calls.
4. Dodać proste reguły idle/active po sprawdzeniu DSL, bounded event loops oraz idempotency.
5. Brak modelu / łączności → Commands i cała reszta działają lokalnie.

**Exit gate:** „ogranicz sesję do 20%” daje ten sam zwalidowany plan co ręczny ALC; testy pokazują odmowę nieznanej/nieautoryzowanej intencji. CLI bez MCP działa jak wcześniej.

### R09 – LAB / PULSE

1. Uzyskać/uzgodnić aktualny kontrakt PULSE (nie zgadywać istniejących endpointów); zdefiniować v1 adaptera i stub/fixture.
2. LAB deleguje lab list i experiment definitions do właściciela PULSE.
3. Obsługa work offer → admission → session/queue → progress → result references → completion/cancel.
4. Resource domain per lab; user i global limits są nadrzędne nad zgłoszeniem PULSE.
5. UI panel labów, ALC namespace, MCP tylko dozwolonych capabilities; brak reimplementacji LINKZ.
6. Gdy kontrakt PULSE obsługuje checkpointy, sprawdzić kontynuację z ostatniego potwierdzonego zapisu oraz odmowę dla niezgodnego zadania.

**Exit gate:** mock/contract conformance i, jeśli PULSE udostępnia zatwierdzone API, realny round-trip z jednym eksperymentem. Rozłączenie PULSE nie przerywa normalnego terminala. Wynik programu nie staje się automatycznie potwierdzonym finding.

### R10 – połączenia i Linux

1. SSH adapter z profile store i verified host key; PTY data stream oraz read/write/resize.
2. SFTP/FTPS file transfer provider, możliwość przerwania i ograniczenie buforów. Plain FTP jako oddzielnie opisany legacy profile.
3. RDP spike z prawdziwym test hostem, ocena native library/licencji i data plane. Wdrożyć dopiero zgodny renderer, nie wymuszać pełnej obsługi w pierwszej wersji.
4. Linux backend i delegated cgroups v2, cross-platform PTY, named socket permissions, publish AOT linux-x64. Ujednolicić UI metadane przy zachowaniu rzeczywistej semantyki OS.
5. macOS spike i capability matrix; pełny parytet nie jest bramką Windows MVP.
6. Zweryfikować zdalne podłączenie drugiego klienta AL do żywej sesji przez uwierzytelniony, szyfrowany transport (SESS-06).

**Exit gate:** każda opublikowana integracja ma prawdziwe testy protokołu, weryfikacji hosta/credential ref, cancellation i awarii połączenia. Nie deklarować wspierania protokołu na podstawie samego renderu mockupu.

### R11 – skalowanie, hardening i wydanie

1. Reproduce benchmark plan z §14. Pomiary 1/4/16/32 sessions i 1/2/4 stateless workers. Zweryfikuj koszty AOT i managed, in-process i IPC.
2. Autoscaler resource-aware z admission, cooldown i bezpiecznym drain; ocena efektywnego throughput oraz overheadu.
3. Security review, parser fuzzing, chaos tests, long-running workloads, installer/upgrade/rollback, external plugin compatibility.
4. Accessibility i ergonomia, dokumentacja administratora, użytkownika i extension author.
5. Release artifacts per supported RID + checksums + signed package jeśli możliwe + dependency inventory, evidence i known limitations.

**Exit gate:** zdane krytyczne bramki §14, żaden otwarty critical safety bug, powtarzalny build oraz jawnie opisane best-effort i unsupported funkcje. Jeśli nie spełniono celu wydajności, nie deklarować go jako osiągniętego – załączyć profile i backlog optymalizacji.

<a id="14-testy-pomiary-i-bramki-wydania"></a>
## 14. Testy, pomiary i bramki wydania

### 14.1. Baseline i eksperymenty

Stacja referencyjna użytkownika: 16 rdzeni, 128 GB RAM, NVIDIA RTX 3070 Ti. Zachować informację o logical processor count, OS build, modelu CPU, planie zasilania, driverach, rozdzielczości i wersjach zależności. Nie zakładać, że „16 rdzeni” zawsze oznacza 16 logicznych wątków.

Porównanie: własny AL managed, AL Native AOT, opcjonalnie istniejące terminale jako baseline przy identycznym shellu, fontach, rozmiarze bufora, danych i liczbie sesji. Zasoby renderera, GUI, process broker, workerów, PTY children i zewnętrznych aplikacji raportować oddzielnie. Cold start mierzyć jako czas do używalnego pierwszego terminala, nie tylko start procesu. 

| ID | Metryka | Cel początkowy (hipoteza / target) | Sposób pomiaru |
|---|---|---|---|
| PERF-01 | Minimalny headless idle private footprint | <= 30 MiB | Po stabilizacji, bez CLI i optional workerów. Raport RSS także, nie zamieniać tych miar. |
| PERF-02 | Desktop idle footprint | <= 100 MiB private memory jako ambitny target | Jedno okno/terminal, bez obciążenia shell i extension children; faktyczne wartości + GPU memory. |
| PERF-03 | Idle CPU | <= 0.2% całego hosta jako target | Co najmniej 60 s po warmup, oddzielnie aktywne/nieaktywne okno, rzeczywiste odświeżanie. |
| PERF-04 | Cold startup | <= 500 ms na referencyjnej stacji jako target | 20 lub więcej prób cold/warm rozdzielnie, median/p95, time-to-usable. |
| PERF-05 | UI / input latency | p95 <= 50 ms po ustabilizowaniu chronionego obciążenia jako target | Od wejścia do widocznego echo, porównanie chroniony/niechroniony identyczny syntetyczny workload. |
| PERF-06 | Streaming | Stabilne 1/5/20 MiB/s workloady syntetyczne lub jawna niższa granica | 1/4/16/32 sessions; notować throughput, dropped data, max buffer, reader stalls. |
| PERF-07 | IPC control responsiveness | Niska p95 podczas saturacji data plane | Local vs IPC, typed command, burst, bounded queue i niezależny stop/resize. |
| PERF-08 | Skalowanie workerów | Dobierać według realnego throughput per CPU/memory, nie liniowego celu | 1/2/4 replicas i obciążenie CPU-bound vs IO-bound, min. kilka powtórzeń. |

Cele PERF są propozycją do kalibracji w R00, nie istniejącymi pomiarami AL. Zmiany po R00 zapisać z uzasadnieniem przed optymalizacją; po zmianach nie porównywać różnych definicji metryk.

### 14.2. Krytyczne testy akceptacyjne

| ID | Scenariusz | Warunek PASS |
|---|---|---|
| AOT-01 | Publish release AOT win-x64 z typed modules | EXE działa bez osobno zainstalowanego .NET runtime; kontrakty przechodzą; brak nieuzasadnionych IL warnings, jawne native dependencies. |
| AOT-02 | External extension | Niezależny EXE rejestruje capability bez dynamicznego managed DLL load w AOT host i bez rekompilacji hosta. |
| PTY-01 | Interaktywny terminal | Real shell/TUI, resize, Ctrl+C, input/Unicode/output; oddzielne PTY sessions. |
| PTY-02 | Szybki output i fragmentacja | Wszystkie istotne bajty/docelowe sekwencje poprawne, bounded memory i jawne policy przy przekroczeniu; brak niekontrolowanego drop. |
| SESS-01 | Utrata klienta i ponowne podłączenie | Po odłączeniu i awarii klienta licznik potomka nadal rośnie. Nowy klient potwierdza tego samego właściciela, generację, proces i działające wejście. Jawne zamknięcie kończy drzewo. |
| SESS-02 | Synchronizacja VT i wielu klientów | Po utracie części zmian ekran, kursor i tryby odpowiadają stanowi właściciela. Tylko jeden klient steruje. Stare uprawnienia wygasają. |
| SESS-03 | Restart Windows i awaria właściciela | Odtworzenie panelu i całego układu zachowuje profile i katalogi. Utracony proces ma status Interrupted, nieosiągalny właściciel Unknown. Zakończone zadania pozostają zamknięte. |
| SESS-04 | Trwałość i prywatność | Przerwany zapis, pełny dysk i nieudana migracja zachowują poprzedni zapis. Sprawdzone limity retencji i usuwanie. Testowy sekret z wyjścia nie trafia do domyślnej migawki. |
| SESS-05 | Wznowienie przez adapter | Poprawna referencja przywraca właściwy kontekst. Dwa równoczesne żądania tworzą najwyżej jedną generację. Brak zgody, niezgodny projekt lub nieznany wynik startu blokują automatyczną próbę. |
| SESS-06 | Zdalny klient AL | Drugi host widzi bieżący ekran po autoryzacji. Odmowa przejęcia blokuje wejście. Po zerwaniu łącza sesja KeepAlive i limity nadal działają na źródłowym hoście. |
| GOV-01 | CPU cap | Kontrolowany wielowątkowy proces + potomkowie saturują grupę; średni CPU time grupy w ustalonym oknie i z tolerancją ustaloną przed testem nie przekracza cap (uwzględnić scheduler interval). |
| GOV-02 | Tree containment & cleanup | Zwykli potomkowie w job/cgroup przed pracą, start fail-closed bez przypisania, stop domain kończy zarządzane procesy zgodnie z polityką. Zweryfikować PID reuse. |
| GOV-03 | Pamięć | Syntetyczne stopniowe alokacje w oddzielnej sesji potwierdzają właściwą OS metrykę hard cap i kontrolowaną reakcję: błąd alokacji / OOM / telemetry. Nie testować przez obciążanie prywatnych danych użytkownika. |
| GOV-04 | Root + domain budgets | Kilka grup naraz, brak podwójnego przydziału i brak przekroczenia parent effective ceiling; test dynamic updates i race. |
| GOV-05 | Unsupported GPU/WSL | UI zgłasza monitor-only/unsupported i nie przedstawia żądania jako skutecznego hard cap. |
| GOV-06 | Desktop responsiveness | Syntetyczny CPU workload przed/po cap; zbierz input latency i telemetry UI. Nie wymuszać arbitralnego usuwania aplikacji spoza AL. |
| REG-01 | Schema registry | Duplicate IDs i złe typy odrzucone; command, palette, settings, MCP, ALC mapują tę samą operację. |
| ALC-01 | Autocomplete and execution | Pojedyncza komenda zakończona EOF, retencja w dniach, prawidłowy prefix, style zmian, read-only constraint, typed errors, scope, brak arbitralnego shell. |
| DISC-01 | Discovery | PATH fixtures, unverified binaries nieuruchomione, manual registration, cache invalidation; real CLI test z dostępnymi agentami. |
| IPC-01 | Deadline/backpressure | Kolejka odrzuca excess, data flood nie blokuje krytycznych komend; niekooperująca praca nie magicznie zwalnia admission. |
| IPC-02 | Peer/auth | Nieznany peer, falsyfikacja source/ID, niezgodny schemat, oversized frame, stale generation i przejście perms odrzucone. |
| EXT-01 | Crash i drain | Worker restartuje zgodnie z backoff, brak błędnych statusów, nie powiela stateful effects. Dormant extension nie uruchamia procesu. |
| AI-01 | Prompt injection & approval | Nieufny log/tekst nie może sam zmienić polityki; MCP caller scoped, increase budget ma odpowiednią zgodę. |
| LAB-01 | Integracja | PULSE contract fixture, valid work admission, progress, cancel, wynik jako ref, brak fałszywego finding podczas disconnect. |
| REM-01 | TLS/host key i file paths | Reject untrusted host/cert bez jawnej decyzji; transfer cancellation; brak wyjścia poza zaakceptowany path. |
| UI-01 | Ergonomia | Split/tab/layout, themes, keybindings, IME/Unicode, accessibility, DPI i resize bez upuszczenia sesji. |
| SAFE-01 | Sekrety i release | Brak sekretów w logach, model input, profilach; integralność pakietu, update/rollback i kompatybilność wersji. |

### 14.3. Evidence i powtarzalność

Przechowywać surowe CSV/JSON pomiarów, timestamp, commit, OS/toolchain, konfigurację limitów, obciążenie, liczby powtórzeń, warmup, median/p95/p99, error rates, metrykę pamięci, test outcome i ograniczenia. Benchmarki zidentyfikowane przed zmianami. Fixtures nie zastępują live tests; jeżeli live CLI, RDP host, WSL, Linux lub GPU telemetry nie są dostępne, oznaczyć NOT RUN, nie PASS.

Po każdej iteracji: aktualizować status Rxx, tabelę testów, evidence paths, ADR, known limitations i listę kolejnych minimalnych prac. Rozbieżność pomiędzy specyfikacją a kodem musi być widoczna, nie ukrywana pod nową nazwą.

<a id="15-instrukcje-dla-agenta-implementacyjnego"></a>
## 15. Instrukcje dla agenta implementacyjnego

### 15.1. Master brief

Jesteś agentem implementującym AL's Terminal według tej specyfikacji. Twoim zadaniem jest dostarczenie działającego, lekkiego AI-first terminala z modularną architekturą, rzeczywistym nadzorem procesów, ALC i extensibility. Nie twórz rozbudowanego IDE ani imitacji funkcjonalności na statycznych ekranach. Rozdziel funkcjonalny moduł, instancję, sesję, widok i resource domain. Użyj .NET 10 LTS, C#, Native AOT-first, Avalonia, ModuleApps jako platformy kontraktów i wykonania. Zachowaj możliwość managed workers i native libraries, gdy wymagane, zgodnie z udokumentowanym ADR.

**Priorytet:** najpierw prawdziwy terminal i potwierdzony hard CPU/memory containment dla całego zarządzanego drzewa, a nie wygląd i mnogość rozszerzeń.

1. Przeczytaj tę specyfikację, aktualne AGENTS/README i rzeczywisty stan repozytorium. Nie zakładaj, że przykładowe API już istnieją.
2. Wyznacz stan R00–R11. Wybierz pierwszy niezakończony gate; prerejestruj plan i test przed implementacją.
3. Stosuj SOLID, szczególnie SRP (§12.5). Pracuj małymi, samodzielnymi zmianami. Rozwiązuj problemy architektury na minimalnej reprodukcji, nie przez globalną przebudowę.
4. Stosuj kompatybilne zmiany w ModuleApps tylko wtedy, gdy są general-purpose i zweryfikowane bez szkody dla istniejących przykładów. Jeżeli zmiana jest tylko potrzebą AL, implementuj w odpowiednim extension lub adapterze.
5. Wymagaj prawdziwej interakcji. Wyłączony/unsupported element w GUI jest uczciwszy niż dekoracyjna kontrolka sugerująca działanie.
6. Mierz wydajność przed i po optymalizacji. Rust/C++ tylko w mierzalnym miejscu, gdzie daje wartość lub wymagany backend. Nie twórz własnego VT/protokołu kryptograficznego bez silnego uzasadnienia.
7. Kontroluj zasoby własnych testów; nie uruchamiaj nieograniczonego fanout ani niebezpiecznych realnych testów na sesjach użytkownika.
8. Nie wprowadzaj sekretów w pliki, logi i test output. Nie przekazuj tokenów do modeli. Nie skanuj innych repozytoriów ani nie modyfikuj PULSE/ModuleApps bez konkretnego zakresu uprawnień.
9. Przed zamknięciem iteracji uruchom testy i publish w zakresie bieżącego gate, sprawdź real output, zaktualizuj evidence oraz known limitations. Jeśli nie można wykonać testu, zapisz NOT RUN i przyczynę.
10. Zgłaszaj potrzebę decyzji architektonicznej, gdy nie można spełnić gate przy zatwierdzonym stacku. Nie zmieniaj fundamentalnej intencji produktu po cichu.

### 15.2. Format statusu każdej iteracji

```markdown
## Rxx status
- Goal:
- Scope and baseline commit:
- Decisions / ADR:
- Responsibility boundaries and SOLID review:
- Files and contracts changed:
- Test evidence (command, environment, actual outcome):
- Performance evidence:
- Known limitations / failed / NOT RUN:
- Security implications:
- Exit gate: PASS | BLOCKED | PARTIAL
- Next smallest step:
```

Ten format ma służyć następnemu agentowi jako precyzyjny kontekst, nie jako ceremonialne raportowanie. Generator kontekstu ModuleApps może być użyty per feature; nie ukrywać przez to testów integracji obejmujących kilka modułów.

<a id="16-ryzyka-decyzje-otwarte-i-zrodla"></a>
## 16. Ryzyka, decyzje otwarte i źródła

### 16.1. Lista ryzyk i kontrola

| Ryzyko | Wpływ | Mitigacja / bramka |
|---|---|---|
| AOT i dynamiczny assembly load/reflection | Wysoki | R00/R01, generated registry, separate Managed worker, publish tests. |
| Nadmierny narzut procesów i HTTP hosting | Wysoki | Default in-process, lazy activation, headless host, benchmark per worker. |
| Job composition / ConPTY race | Krytyczny | Start under enforced containment, fail closed, real R00/GOV tests. |
| Memory limit różny między OS | Wysoki | Typed metrics, idempotent effective policy, capability matrix, platform-specific tests. |
| Ograniczony hard GPU cap | Średni/wysoki | Monitor + cooperative queueing, jawny Unsupported zamiast fikcyjnych limitów. |
| PTY render i agent TUI compatibility | Wysoki | Reuse VT, replay fixtures, Unicode and resize tests, real CLI runs. |
| Data plane zjada RAM lub blokuje control | Wysoki | Bounded buffers, separate channels, saturation/backpressure tests. |
| Dynamic plugin trust i version drift | Krytyczny | Manifest, permissions, protocol schema version, process isolation, podpis/verify, explicit trust. |
| AI wykona efekt pod wpływem złośliwych danych | Krytyczny | Structured planner, caller permissions, untrusted output, consent, no shell fallback, injection tests. |
| Autoscaling powoduje dodatkowy load | Wysoki | Resource-aware admission, measured reservations, hysteresis, idle drain. |
| Złożoność i duplikacja ModuleApps/PULSE | Wysoki | Własność kontraktów, reusable extensions w ModuleApps tylko po dowodzie, API adapter LAB. |
| Scope creep desktop | Średni | MVP gates, moduły optional, nie budować RDP przed podstawami. |

### 16.2. Decyzje otwarte R00 i później

1. Dokładny VT engine i renderer: test licencji, maintenance, AOT, sekwencji TUI oraz wydajności.
2. Minimalna powierzchnia zmiany ModuleApps: source generator w frameworku vs first-party adapter AL zależnie od konsekwencji testów zgodności.
3. Pomiar kosztu niezależnego AL.Runtime i wybór czasu bezczynności przed wyjściem. Dla sesji trwałych obowiązuje §4.1.
4. Binary framing v1 i docelowa optymalizacja shared memory (dopiero po pomiarach).
5. Dokładny package format i model podpisów/dystrybucji. W repozytorium produktu konieczne LICENSE i ThirdPartyNotices; sprawdzić także publiczne zasady użycia nazwy/brandingu przy dystrybucji.
6. Sposób bezpiecznej deklaratywnej kompozycji widoków external extensions.
7. Wybrany MCP SDK i NLP provider (brak wymogu konkretnego dostawcy).
8. Potwierdzenie protokołu i aktualnych możliwości PULSE przed LAB.
9. Wspierane platformy i hardware dla poszczególnych hard limits, szczególnie GPU i macOS.

### 16.3. Materiały referencyjne

Repozytorium ModuleApps i konkretna sprawdzona wersja:
- [README — pinned commit](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/README.md)
- [Operations and scaling](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/docs/operations.md)
- [Message transport](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/docs/transport.md)
- [Measurements](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/docs/measurements.md)
- [ModuleHost / Program.cs](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/platform/ModuleHost/Program.cs)
- [WorkerPlan](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/platform/Hosting/Ipc/WorkerPlan.cs)
- [ReceiverTable](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/platform/Core/ReceiverTable.cs)
- [MessageCodec](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/platform/Core/MessageCodec.cs)

Oficjalne informacje platformowe:
- [Microsoft: Native AOT deployment overview](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
- [Microsoft: .NET releases and support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)
- [Microsoft: System.Text.Json source generation](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/reflection-vs-source-generation)
- [Microsoft: P/Invoke source generation](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/pinvoke-source-generation)
- [Avalonia: Native AOT](https://docs.avaloniaui.net/docs/deployment/native-aot)
- [Avalonia: compiled bindings](https://docs.avaloniaui.net/docs/data-binding/compiled-bindings)
- [Microsoft: Pseudoconsole session (ConPTY)](https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session)
- [Microsoft: Job Objects](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
- [Microsoft: Job Object CPU rate control](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information)
- [Microsoft: Job Object extended limit information](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information)
- [Linux: cgroup v2](https://docs.kernel.org/admin-guide/cgroup-v2.html)
- [NVIDIA: NVML API](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html)

Repozytoria/kandydaci implementacyjni do weryfikacji licencji i dopasowania:
- [Devolutions Terminal](https://github.com/Devolutions/devolutions-terminal) – realny przykład C#/.NET 10/Avalonia/Native AOT.
- [AvaloniaTerminal](https://github.com/scotmcc/AvaloniaTerminal) – kontrolka i przykładowe wykorzystanie ConPTY.
- [IronRDP](https://github.com/Devolutions/IronRDP) – kandydat backendu RDP.
- [AL/PULSE ecosystem: clickbytes](https://github.com/clickbytes) – konkretne kontrakty PULSE i LINKZ trzeba zweryfikować przed integracją.

### 16.4. Status tej specyfikacji

Specyfikacja łączy decyzje zaakceptowane koncepcyjnie podczas projektowania z nowymi propozycjami API i wykonania. Nazwa EMA, wersjonowanie ALC v0.1, domyślne placement modes, przykładowe budżety, targety wydajności i szczegółowy roadmap są propozycjami autora do weryfikacji w R00. Wybrano język polski z angielskimi identyfikatorami. 

Pomiary ModuleApps pochodzą z jego dokumentacji; nie były powtórzone. Nie skompilowano AL ani nie zweryfikowano wszystkich zależności pod Native AOT. Nie tworzono repozytorium ani nie modyfikowano ModuleApps, PULSE lub LINKZ. Wersja ta opisuje plan i acceptance criteria, nie stan już ukończonej aplikacji.

---

**Ostateczne kryterium produktu:** użytkownik może otworzyć istniejące AI CLI w natywnych, konfigurowalnych sesjach terminalowych, zarządzać nimi poprzez spójne polecenia ALC lub NLP i skutecznie ograniczać ich lokalną moc obliczeniową. Kolejne rozszerzenia zwiększają możliwości bez przymusowego narzutu na każdy start aplikacji.
