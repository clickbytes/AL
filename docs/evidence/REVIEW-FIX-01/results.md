# REVIEW-FIX-01 · poprawki po przeglądzie Desktop i klienta sesji

Iteracja z 20.12.2026 w AL od `63455c4` i zastanego drzewa roboczego. Od zabezpieczenia stanu wejściowego do zamknięcia weryfikacji minęło około 26 minut. Prowadzący zintegrował trzy równoległe wątki w jednym drzewie. Kopia wejściowa z patchem binarnym, statusem i kopiami plików nieśledzonych jest w `F:\Build\AL\fix01-lead\baseline`. CodeGraph posłużył do nawigacji po symbolach, z pominięciem zagnieżdżonego `AL/`.

## Zakres zmian

| Wątek | Wynik | Wdrożenie |
|---|---|---|
| A · Session Manager i zajętość | PASS | Presenter zachowuje potwierdzone żądanie otwarcia dla tej samej tożsamości hosta i wylicza kompletne wiersze. Błąd wiersza jest niezależny od komunikatu sekcji. Przyciski zachowują geometrię i nazwy dostępne. Observe ma jednokrotny opis celu. |
| B · Kanał sesji i granice UI | PASS | Odrzucona operacja zachowuje kod v1. Uszkodzona wymiana zamyka kanał i uruchamia jedno ponowne połączenie z hostem. Reconnect odświeża inwentarz i wygasza starą dzierżawę. Wyjątki akcji UI trafiają do diagnostyki z typem i stosem. |
| C · Fokus, potwierdzenia i motywy | PASS | Panel główny i dodatkowy mają wspólną rolę fokusu. Nazwy powtarzających się paneli są rozróżniane w widoku. `ConfirmationKind` wybiera bezpieczny fokus dla operacji destrukcyjnej. Okna używają ról motywu do zaznaczenia i stanów, kwadratowych ramek i wariantów akcji. |
| Prowadzący · integracja i dokumentacja | PASS | Wspólne rejestracje prób, pozostałe granice `UiCommand`, styl przycisków Chrome i Find, motyw Resource managera, angielskie README i aktualizacja historii terminala. Pusty stary katalog `src/AL.Terminal/` usunięto lokalnie. |

Zmiany zachowują wartości kodów protokołu v1 i format istniejących zapisów. Wymóg własności został przejrzany na podstawie kart i patcha wejściowego. Drobne zmiany w plikach współdzielonych, w tym rejestracja testów, zostały skoordynowane przez prowadzącego.

## Niezależne próby na kodzie sprzed poprawek

| Próba | Oczekiwany wynik | Dowód w `F:\Build\AL\fix01-lead\logs` |
|---|---|---|
| A · `AcknowledgedLaunchSurvivesRefreshAsync` | FAIL. Udane odświeżenie ponownie odblokowało tożsamość już uruchomionego hosta. | `baseline-Release-AL.Desktop.Tests.log` |
| B · `LaneFailureChecks` | FAIL. Dotychczasowy kanał zgłaszał `InvalidOperationException: unknown_op` zamiast typowanej odmowy. Na kopii dodano wyłącznie deklaracje typów potrzebne do kompilacji testu. | `baseline-B-build.log`, `baseline-B-lane.log` |
| C · `test_source_text.py` | FAIL. Wykryte oba wadliwe ciągi w `TerminalWindow.cs`. | `baseline-C-source.log` |

W izolowanych wariantach wątku B próby B1–B5 zakończyły się na właściwych asercjach. Warianty przywracały ogólną odmowę, wyłączały wywołanie ścieżki reconnect, zmieniały wartość przewodową, ujawniały surowy tekst wyjątku albo pomijały wychwycenie go na granicy UI. Logi `red-B1.log`–`red-B5.log` są w `F:\Build\AL\fix01-b\logs`.

Próby A1–A4 uruchomiono ze starym presenterem. A5–A7 uruchomiono z przywróconą wcześniejszą nazwą automatyzacji, powtórzonym celem Observe oraz bez rezerwy szerokości. Oczekiwane FAIL są w `F:\Build\AL\fix01-a\logs\presenter-red.log` oraz `a5-red.log`–`a7-red.log`.

W C odtworzono rozpoznawanie destrukcji po nazwie przycisku, brak obrysu głównego panelu i zaznaczenie w kolorach systemu. Testy z tymi zachowaniami zakończyły się oczekiwanym FAIL. Dowody są w `F:\Build\AL\fix01-c\logs\baseline-modal.log` i `baseline-visual.log`.

Pozostałe izolowane próby C z logami `baseline-*-run.log` wykryły powtórzoną nazwę powłoki, niepoprawny tryb jasny, zaokrąglenie nakładki, brak wariantu przycisku i wcześniejsze etykiety terminala. Próby na kopiach zachowują nowe interfejsy testowe, a odtwarzają wcześniejsze zachowanie w sprawdzanym miejscu.

## Usterki wykryte w pierwszej integracji

- Stan zajętości docinał „Searching…” przy 150% DPI. Dodano zapas na zaokrąglenie krawędzi w układzie kontrolki i utrzymano test szerokości przy wszystkich skalach. Pierwsze błędy są w `logs\Debug-DesktopDpi.first-pass.log` i `logs\Release-DesktopDpi.first-pass.log`.
- Wyjątek akcji przy aktywnym splicie aktualizował stan głównego panelu. Nowy test DesktopDpi kończył się FAIL w `logs\split-status-red.log`. Reporter kieruje dziś komunikat do kontrolera aktywnego panelu.
- Pierwsza paczka przeszła sześć z ośmiu sond. `workspace-probe` wykazał, że wiązanie akcji Screen nadpisywało cel Observe i uniemożliwiało wyszukanie terminala po PID. `snapshot-probe` wykazał ukrycie `Interrupted` przez domyślną nazwę wygenerowaną z zapisanego profilu. Zachowano cel przypisany przez akcję i szczegół tymczasowego panelu bez aktywnego terminala. Pierwsze wyniki pozostały w `regression\summary.json` oraz `logs\native-regression.first-pass.log`.
- Pierwsza publikacja wymagała korekty lokalnego parametru `NUGET_PACKAGES`. Projekt składa ścieżkę licencji przez konkatenację z `NuGetPackageRoot`, dlatego przekazano katalog z końcowym ukośnikiem. Naprawa była w lokalnym skrypcie na F:.

## Weryfikacja zintegrowanego drzewa

Polecenia i wyniki poniżej dotyczą Windows x64 i katalogu `F:\Build\AL\fix01-lead`. Wywołania uruchomiono przez `rtk proxy`, z `TEMP`, `TMP`, stagingiem i artefaktami na F:. Pakiety i przypięta biblioteka terminala znajdują się w `inputs`. Skrypt wykonawczy na F: przechowuje pełne parametry prób.

| Próba | Polecenie | Wynik | Dowód względem katalogu prowadzącego |
|---|---|---|---|
| Release i DesktopDpi | `test.py managed Release` | PASS 14/14 | `logs\Release-build.log`, `logs\Release-DesktopDpi.log`, `dotnet\Release\bin` |
| Debug i DesktopDpi | `test.py managed Debug` | PASS 14/14 | `logs\Debug-build.log`, `logs\Debug-DesktopDpi.log`, `dotnet\Debug\bin` |
| Tools | `python -B -m unittest discover -s tools/r02` | PASS 49/49 | `logs\tools-r02.log` |
| Makieta | `node --test docs/mockups/tests/regression.cjs` | PASS 6/6 | `logs\mockup.log` |
| Wyjątek dyspozytora | Osobny program headless z aktywacją okna i jego rejestracją zasymulowaną w harnessie | PASS. Okno pokazało bezpieczny stan i obsłużyło kolejne zdarzenie. | `active-ui-check\Program.cs`, `logs\dispatcher-active-window.log` |
| Publikacja Native AOT | `publish.py ... --tests --disable-build-servers --parallel-apps` z izolowanej kopii źródeł | PASS | `logs\native-publish-verified.log`, `native-result` |
| Regresja Native AOT | `regression.py <stage> <reports>` | PASS 8/8 | `regression-verified\summary.json` |
| WindowRecovery | `tests/Integration/WindowRecovery/run.py <stage>\lab` | PASS | `logs\window-recovery.log`, `tmp\AL-WR-lwns4jgq\result.txt` |

Osiem sond z wynikiem PASS to `self-test`, `probe`, `preview`, `vim-probe`, `workspace-probe`, `snapshot-probe`, `cli-probe` i `extension-probe`. Weryfikacja plików obu paczek przeszła przed ich uruchomieniem.

WindowRecovery skopiował ten sam pakiet `lab`, sprawdził sumy obrazu hosta i fixture, po czym podmienił Desktop na sondę zbudowaną w prywatnym katalogu. Zaliczył m.in. odzyskanie obrazu terminala po luce, przejście z alternatywnego bufora, przerwanie procesu przez Ctrl+C i sprzątanie sesji.

Przegląd odpowiedzialności objął presenter i renderowanie wierszy A, transport oraz klasyfikację błędów B, style i nazwy widoków C. Weryfikacja obejmuje dyspozytor, obsługę aktywnego splitu, wycofanie starej dzierżawy i brak ponowienia przerwanej operacji. `git diff --check` przeszedł.

96 zrzutów z ośmiu motywów przy 100% i 200% jest w `evidence\Release\visual-consistency`. Lista Sessions w próbie używa danych syntetycznych. Kontrolki przełączników, pól wyboru oraz uchwyty przewijania mają własne szablony. Oględziny obejmowały m.in. aktywny split w Paper i potwierdzenie End terminal w Carbon.

Paczka gotowa do uruchomienia ma ścieżkę `F:\Build\AL\fix01-lead\native-result\app\AL.Desktop.exe`. Jej manifest `native-result\app.json` zawiera SHA-256 każdego pliku, a SHA-256 manifestu wynosi `581db8e737172dc234cfed6f4bb339f49f5ea8210828f6385fedf1b6bd086a76`. SHA-256 Desktop to `18e4abf5de4712e8a48be493b2dbf0b8a3ac4fe7a263d2b722f93123832217f6`. 358 wejść publikacji sprawdzono bajt po bajcie między checkoutem i kopią na F:. Katalogi `native-result\source`, `native-result\evaluation` i `native-result\artifacts` zawierają dane pośrednie. `native-result\lab` służy próbom.

Sygnały `AppDomain.UnhandledException` i `TaskScheduler.UnobservedTaskException` nie były wstrzykiwane. Przeprowadzono symulację uruchomienia drugiego Desktop i anulowania dialogu zarządzania hostami. Fizyczne uruchomienie drugiego obrazu Desktop po kliknięciu Open host oraz timeout tego launchera pozostają NOT RUN. Uwzględniono w raporcie różnicę między obliczoną geometrią headless i uruchomieniem natywnych sond Win32.

## Punkt wznowienia

Bramka AL jest PASS dla uzgodnionego zakresu REVIEW-FIX-01. Decyzje Q-1–Q-4 i przebudowa nawigacji pozostają w planie przeglądu. Budowy, staging i raporty były na F:. Repozytorium pozostaje na `63455c4` ze zmianami roboczymi.

Zaproponowany podział commitów obejmuje A · Session Manager, zajętość i Observe, B · transport sesji i raportowanie błędów, C · fokus, potwierdzenia i style motywu oraz dokumentację. Pliki z fragmentami kilku wątków wymagają selektywnego dodania po zgodzie na commity. Kopia `baseline\wip.diff` pozwala rozpoznać zastane fragmenty podczas przeglądu każdego commitu.
