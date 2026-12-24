# M4a · Wspólny adapter AL dla hosta sesji

19 grudnia 2026. **Wybór do [M4b](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/plans/MODULEAPPS-SESSIONS.md#m4b--integracja-wybranego-wariantu) obejmuje wariant A.** Oficjalne kontrakty ModuleApps 0.3.0 pozostają podstawą operacji. AL zarządza ich statycznym wiązaniem i cyklem życia modułów. Pełny hosting ModuleApps pozostaje otwarty. Ta próba dotyczy wyboru zależności, a odbiór integracji produkcyjnej należy do M4b.

## Co uruchomiono

[Scenariusz](https://github.com/clickbytes/AL/tree/19a8f4c/spikes/ModuleAppsHosting/Scenario.cs) używa wspólnych implementacji handlerów i odbiorcy oraz prawdziwych kontraktów AL `ListSessions`, `ClaimSession`, `SessionInfo` i `WriterChanged`. Każdy świeży proces obsługuje jedną dzierżawę w pamięci. Lista zwraca początkowy stan, claim zwiększa epokę i publikuje dokładnie jedno zdarzenie z generacją, identyfikatorem, sekwencją i stanem zajęcia. Ponowny claim ze starą epoką ma zwrócić `stale_epoch`. Próba zatrzymuje kolejny odczyt wewnątrz handlera, anuluje go, sprawdza `OperationCanceledException` i ponownie odczytuje stan. Wymaga jednego zwolnienia klienta i zakończenia procesu.

Lokalne zdarzenie M3 nie ma `OperationAttribute`. Oficjalny `Core/Unit.Op` wymaga atrybutu również dla zdarzeń. We wszystkich wariantach cienka koperta `ChangeNotice` nadaje identyfikator tylko w eksperymencie. Wewnątrz przekazywany jest cały `WriterChanged`. Nie zmieniono protokołu, procesu terminala ani zabezpieczeń IPC.

| Wariant | Sposób użycia i granice API | Dodatkowe zależności względem A |
|---|---|---|
| [A · adapter statyczny](https://github.com/clickbytes/AL/tree/19a8f4c/spikes/ModuleAppsHosting/StaticAdapter.cs) | Wzorzec [R01](R01.md) z `ModuleHost.StartAsync`, `Get`, `DisposeAsync`, dwoma `LocalClient` o pojemności 4 i `LocalPublisher`. Te typy są wewnętrzne. Projekt próby kompiluje pięć istniejących plików przez `Compile Include` bez nadawania dostępu do produkcyjnych zestawów. Stop domyka obie kolejki. | 0. Wspólna baza to `AL.Session.Contracts`, `ModuleApps.Abstractions` i pakiet `Microsoft.Extensions.DependencyInjection.Abstractions`. |
| [B · Core](https://github.com/clickbytes/AL/tree/19a8f4c/spikes/ModuleAppsHosting/Official.cs) | Publiczne `Runtime.Composition.Build`, `Ready`, `Extensions<T>` i `Dispose`. Dwa `IAppModule` deklarują `Handle`, `Require`, `Publish` i `Subscribe` przez `IModuleBuilder.Messages`. Oficjalny transport wewnątrz procesu działa bez HTTP i drugiego IPC. | +3 projekty ModuleApps (Core, SDK, Transport.InProcess), +9 pakietów NuGet. |
| [C · Hosting](https://github.com/clickbytes/AL/tree/19a8f4c/spikes/ModuleAppsHosting/Official.cs) | `ModuleApp.CreateBuilder`, `UseManifest`, `Modules.Add`, `Build`, `RunAsync` i `DisposeAsync`. `IHostedService` udostępnia klienta z kontenera modułu, test czeka na `IAvailability.Ready` i po anulowaniu sprawdza `StopAsync`. | +6 projektów (jak B oraz Hosting, AspNetCore, Transport.IPC), +9 pakietów i framework `Microsoft.AspNetCore.App`. |

Liczba pakietów pochodzi z `project.assets.json` projektu próby, typ `package`, wraz z zależnościami przechodnimi. Profile zarządzane mają odpowiednio 1, 10, 10 pakietów, AOT dodaje każdemu trzy składniki kompilatora i linkera. Warianty A i B nie inicjują serwera. W C pięć uruchomień z działającą serializacją potwierdziło w logach Kestrela nowy nasłuch `http://127.0.0.1:<port>`. Kod `HttpPipeline` i `Operations` mapuje `/livez`, `/startupz`, `/readyz`, `/healthz` oraz `/healthz/{modules,flows,instances,dashboard}`. Brak izolowanych workerów i tokenu administracyjnego w tej konfiguracji. Nie wykonywano skanowania portów.

## Pomiary

Windows x64, SDK 10.0.403, Release, publikacje samodzielne, bez PDB. `managed` włącza refleksję JSON, `strict` wyłącza ją zgodnie z `AL.SessionHost`, `aot` dodatkowo włącza Native AOT. Opublikowano i uruchomiono wszystkie dziewięć wariantów. Wyniki to mediany z pięciu osobnych procesów po udanym przebiegu, przy błędzie kończymy daną serię na pierwszej próbie.

| Wariant | Bajty publikacji | Ostrzeżenia | Gotowość ms | Pierwsza lista ms | Cały proces ms | Private MiB | RSS MiB | Scenariusz |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| A managed | 80766717 | 0 | 27.922 | 39.422 | 151.665 | 8.07 | 23.38 | 5/5 |
| B managed | 81343881 | 0 | 57.423 | 103.777 | 189.712 | 9.30 | 31.48 | 5/5 |
| C managed | 110859211 | 0 | 134.598 | 162.526 | 241.212 | 13.15 | 44.21 | 5/5 |
| A strict | 80766718 | 0 | 11.526 | 15.856 | 67.405 | 8.19 | 23.48 | 5/5 |
| B strict | 81343882 | 0 | — | — | — | — | — | błąd odczytu listy |
| C strict | 110859212 | 0 | — | — | — | — | — | błąd startu |
| A aot | 1961984 | 0 | 0.061 | 0.235 | 17.536 | 4.70 | 9.20 | 5/5 |
| B aot | 3454976 | 50 | — | — | — | — | — | błąd odczytu listy |
| C aot | 18236236 | 132 | — | — | — | — | — | błąd startu |

Czas do gotowości i czas do pierwszej listy liczymy od początku kompozycji w `Main`, cały proces od wywołania do zakończenia. Private i RSS to `PrivateMemorySize64` i `WorkingSet64` po ostatniej odpowiedzi przed zatrzymaniem hosta. Nie są to szczyty ani koszt Desktop. Równoległe obciążenie maszyny, kolejność i cache ograniczają porównywalność czasów. To sprawdzian funkcjonalny z pomiarem orientacyjnym. Nie porównujemy wydajności kolejek pod obciążeniem.

* **A** przeszedł wszystkie profile bez ostrzeżeń i dodatkowego nasłuchu.
* **B** przeszedł cały scenariusz w managed. W strict i AOT zwraca `ModuleError("internal_error")` już przy pierwszej liście. `FirstChanceException` w obu próbach ujawnił `InvalidOperationException` z wyłączonej serializacji refleksyjnej. `Core/MessageCodec` wywołuje `JsonSerializer` bez wygenerowanego kontekstu również w drodze lokalnej. Pierwszy eksperyment AOT bez zachowania konstruktorów zatrzymywał się wcześniej w DI. W wynikach powyżej `DynamicDependency` zachowuje publiczne konstruktory własnych handlerów i odbiorcy. Ostrzeżenia AOT obejmują `IL2026×11`, `IL3050×31`, `IL2070×2` i `IL2072×6`, m.in. dla `MakeGenericType` i serializacji.
* **C** w managed przechodzi scenariusz, ale dodaje niepotrzebny w AL nasłuch. W strict i AOT `Hosting/ReleaseFiles.Read` kończy start przy odczycie manifestu przez `JsonSerializer.Deserialize`. Ostrzeżenia AOT to `IL2026×45`, `IL3050×67`, `IL2070×6`, `IL2072×6`, `IL2057×6` i `IL2075×2`. Liczymy wystąpienia w pełnym logu publikacji, bez wyciszenia diagnostyki.

## Powtórzenie i skutki

Kod próby usunięto z drzewa. Polecenie poniżej działa na commicie `19a8f4c`.

Z katalogu repozytorium z przypiętym ModuleApps `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e` w `artifacts/dsModuleApps`, Pythonem 3.10+ i narzędziami Native AOT dla Windows x64 uruchom [skrypt](https://github.com/clickbytes/AL/tree/19a8f4c/spikes/ModuleAppsHosting/compare.py).

```powershell
$out = Join-Path $env:TEMP ("AL-M4a-" + [guid]::NewGuid())
rtk proxy python -B spikes/ModuleAppsHosting/compare.py $out
```

Każda para wariant–profil dostaje osobne `--artifacts-path`, `publish.log`, `run-*.log` oraz `report.json` z próbkami i listą zależności. Pełne porównanie zwraca kod 1, gdy któryś wariant zgłasza ostrzeżenia, błąd lub nasłuch. Dla tej wersji oczekiwany jest kod 1. Samo `--variants A` z nowym katalogiem powinno zwrócić 0.

W M4b udostępnić hostowi wyłącznie wymagane typy AL.Modules.Core, zachować jawne przypisania tras i oddzielić wspólny dispatch od kodu Grid, Display i EXE AL.Runtime. Nie kopiować plików źródłowych do produkcji. Żaden wynik nie uzasadnia przeniesienia autoryzacji z warstwy połączenia ani zastąpienia kolejki zdarzeń M3 synchronicznym rozgłaszaniem. Próba nie obejmuje PTY, rozłączeń, przepełnień, równoległych zmian dzierżawy ani izolacji mutowalnych danych. B warto ponownie rozważyć, gdy publiczne API obsłuży statyczną rejestrację i serializację bez refleksji w AOT. Warunkiem dla C jest również tryb bez dodatkowego serwera.
