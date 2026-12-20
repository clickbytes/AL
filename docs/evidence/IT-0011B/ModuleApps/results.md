# Sterowanie sesjami AL × ModuleApps

[Plan i warunki decyzji](../../../plans/MODULEAPPS-SESSIONS.md) · [ADR](../../../adr/SESSION-MODULE-HOST.md) · [Wyniki porównania](M5/results.md)

Wersja robocza po M4. A to 8678193129d1c15c2e33afbd38afa51c73cd29f0. B identyfikujemy przez [skróty publikacji](M0/results.md), bez nadawania jej numeru wydania. Nie utrwalano oddzielnych commitów M1, M2 i M3. Dowodem końcowym jest ponowne badanie zintegrowanej paczki po poprawkach z przeglądu.

| Obszar | Status | Dowód i następna czynność |
|---|---|---|
| [M0](M0/results.md) | Baza funkcjonalna odtworzona | Zachować pin klienta A i wejść, przy wnioskowaniu uwzględnić szum A/A. |
| [M1](M1/results.md) | Implementacja i próby zaliczone | Pięć dróg tworzenia, własność procesu i miejsca. Dalsza kontrola na obciążonych hostach. |
| [M2](M2/results.md) | Implementacja i próby zaliczone | Cztery operacje, kontrola uprawnień i kompensacja. Pozostaje ręczny przegląd wszystkich widoków w dwóch oknach. |
| [M3](M3/results.md) | Implementacja i próby zaliczone | Sześć zdarzeń, wolny odbiorca i migawka. Osobno sprawdzić wstrzykiwanie awarii konsumenta pod koniec długiej próby. |
| [M4](M4/results.md) | Statyczna kompozycja AL | 15 tras i dwa moduły. Wrócić do oceny oficjalnego hostingu po zmianie obsługi AOT przez bibliotekę. |
| [M5](M5/results.md) | Osobna bramka | Zachować oddzielne wyniki managed i Native AOT. Wynik poprawności nie zastępuje oceny kosztu. |

## Regresja Windows x64 na B

| Przebieg | Wynik |
|---|---|
| AL.slnx Debug i Release, oddzielne katalogi artefaktów | Oba buildy udane. 13/13 samodzielnych programów testowych w każdej konfiguracji oraz DesktopDpi do skali 2. |
| AL.Runtime, verify.ps1 -Full | 47 par i 94 wyniki procesów. Przeszły obie konfiguracje przepływu, 30 odzyskań i 540 wygaśnięć na wariant dla prób buforowania i odbiorcy, reguły, 6 wyścigów, 54 wyniki klientów, 12 wyjść właściciela oraz pomiar idle. |
| Native AOT Debug | Udane self-test z porównaniem pikseli i probe z powłokami. |
| Native AOT Release | Udany audyt wejść i 8/8 w regression.py. WindowRecovery przeszedł do session_cleanup, w tym przywrócenie głównego widoku, aktywny licznik i Ctrl+C. |
| Dodatkowe próby Release | 11/11. Terminal, własność, kanały, przydział miejsc, dwa okna, normal, crash, update, owner, 8 prób izolacji i 24 przejścia przy wygaśnięciu. 12 zmian właściciela w próbach wygaśnięcia. |
| Przejście A → B i powrót | runtime_probe.py z --rotate i zaufanym weryfikatorem A potwierdził odrębne generacje i powrót do żywej powłoki. Wymiana samego Desktop na B zachowała proces i hosta. W obu próbach przeszły obserwacja, przejęcie, potwierdzenie wejścia i wyjście po bezczynności. |
| Launchery | run.ps1 i run-debug.ps1 z -BuildOnly -AuditInputs zbudowały paczki. To sprawdzenie budowania, nie test ręcznej pracy w domyślnym profilu. |
| Narzędzia | 45 testów Python w tools/r02. Zweryfikowano również archiwum RC06 bez zmiany jego danych. |

## Granice oceny

Prace wykonywano na prywatnych instancjach. Nie zmieniano sesji użytkownika ani wersji przypiętego ModuleApps. Oddzielny odbiór dwóch domyślnych katalogów w prywatnym profilu i inne systemy operacyjne pozostają otwarte. Decyzja o publikacji wymaga osobnego odbioru. Odtworzenie komend regresji opisuje [procedura planu](../../../plans/MODULEAPPS-SESSIONS.md#powtarzalny-odbiór-i-przekazanie).
