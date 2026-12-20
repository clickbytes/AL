# DISK-HYGIENE-01 · wyniki

Data: 2026-12-20. Zadanie: usunąć przyczyny narastania artefaktów budowania do około 100 GB. Zmiany są niezatwierdzone w repozytorium. Istniejące dane nie zostały usunięte.

## Przyczyny (zmierzone)

| # | Przyczyna | Pomiar |
|---|---|---|
| 1 | `publish.py` zostawiał katalog `artifacts/` (pliki pośrednie Native AOT) w każdym etapie. Sprzątał go tylko `run.ps1`, i to nie po przerwaniu ani z `-KeepBuildFiles`/`-AuditInputs`. | etap `--tests`: 2,12 GiB, z czego 1,94 GiB (91%) to pliki pośrednie |
| 2 | Brak retencji: każde uruchomienie `run.ps1` z chybionym cache dodawało `run-release-<guid>` lub `run-debug-<guid>`, także nieudane i puste. | `artifacts/` 61,1 GiB w 228 katalogach, 192,8 GB w 319 katalogach podczas wcześniejszego przeglądu |
| 3 | `session-runtime/` nie było nigdy przycinane. | 0,69 GiB, 9 generacji |
| 4 | `tests/Integration/WindowRecovery/run.py` tworzył `%TEMP%\AL-WR-*` i nigdy go nie usuwał. | 50 katalogów po 0,5-0,6 GiB (26 GiB) |
| 5 | Katalogi robocze agentów w `%TEMP%` na C: (np. `AL-CG00-*`, `AL-migrate-*`) i zadania w `F:\Build\AL`. | około 89 GiB w `AL-*` na C:, 17 GiB w `F:\Build\AL` |

## Zmiany

| Plik | Zmiana |
|---|---|
| [publish.py](../../../tools/r02/publish.py) | Katalog pośredni jest usuwany po każdej publikacji, także nieudanej. `--keep-intermediates` zachowuje go. `--work-dir` (lub `AL_BUILD_WORK`) przenosi go na inny dysk. `-AuditInputs` zachowuje go zawsze. |
| [Release/cleanup.py](../../../tools/r02/Release/cleanup.py) | Wspólne usuwanie drzewa: nie podąża za dowiązaniami i junctionami, zdejmuje atrybut tylko do odczytu, ponawia próbę. |
| [prune.py](../../../tools/r02/prune.py), [Maintenance/](../../../tools/r02/Maintenance) | Plan i usuwanie starych wpisów. Domyślnie tylko plan, kasowanie wymaga `--apply`. |
| [run.ps1](../../../run.ps1) | Przekazuje `--keep-intermediates`, usunięto zdublowane sprzątanie, po udanym starcie wywołuje `prune.py --scope launcher` (best effort, z pinem wybranej paczki). |
| [WindowRecovery/run.py](../../../tests/Integration/WindowRecovery/run.py) | Po sukcesie usuwa `lab`, `desktop` i `source` (około 0,5 GiB), zostawia wynik i log. Po porażce zostawia wszystko. `AL_KEEP_TEST_TEMP=1` wyłącza sprzątanie. |
| [AGENTS.md](../../../AGENTS.md), [README.md](../../../README.md), [tools/r02/README.md](../../../tools/r02/README.md), [RELEASE-BUILD-CACHE.md](../../plans/RELEASE-BUILD-CACHE.md) | Zasady, polecenia i status B3.2. |

### Reguły retencji (`Maintenance/retention.py`)

- `run-release-*`: zostają 2 najnowsze kompletne (`run.ready` i `app/AL.Desktop.exe`), `run-debug-*`: 1 najnowszy. Reszta jest usuwana po godzinie bezczynności.
- Niekompletne wpisy `run-*` są usuwane po godzinie bez zmian w całym drzewie. Aktywna budowa zawsze ma świeże pliki.
- Nigdy nie są usuwane: `artifacts/dsModuleApps`, `artifacts/IT-*` (dowody iteracji, cytowane w README), wpis wskazany przez `--keep`, wpisy zmienione w ostatniej godzinie, linki, wpisy z działającym procesem (każdy proces, którego plik wykonywalny leży w katalogu).
- Etapy z `source/`: pliki pośrednie `artifacts/` są przycinane po godzinie, cały etap po 72 godzinach.
- `session-runtime`: zostają 2 najnowsze generacje, każda używana przez proces i każda zainstalowana w ciągu 7 dni.
- `--temp`: katalogi `AL-*` w katalogu tymczasowym po 48 godzinach. `AL-VTAlt0003` (przypięty pakiet Devolutions) jest chroniony.
- Nieznane katalogi są tylko raportowane, chyba że podano `--other-days`.
- Gdy nie da się wylistować procesów, program kończy się błędem i nic nie usuwa.

## Weryfikacja

| Sprawdzenie | Wynik |
|---|---|
| `python -B -m unittest discover -s tools/r02` | 73/73 (49 wcześniej, 5 testów etapu, 19 testów retencji i usuwania) |
| Mutacje retencji (limit 2 -> 5, pominięcie sprawdzenia procesu) | oba przypadki wykryte przez testy, kod przywrócony |
| Prawdziwa publikacja Release Native AOT, `--work-dir F:\Build\AL\disk-lead\work` | exit 0. Katalog roboczy usunięty po budowie. Etap `F:\Build\AL\disk-lead\stage1`: 52,0 MiB, bez `artifacts/`, z `app/`, `source/`, logami i `runtime-build.json`. Szczyt katalogu roboczego w próbkowaniu co 15 s: 282 MiB. |
| Nieudana publikacja (błąd linkera) | `work` usunięty, w etapie zostają logi |
| `run.ps1` | parser bez błędów |
| Plan `prune.py --temp` na prawdziwych danych (tylko podgląd) | domyślnie 4 puste niedokończone wpisy `run-*`, 0,00 GiB. Przy `--temp-hours 6 --stage-hours 6`: 65,4 GiB (39,3 GiB w 358 katalogach `AL-*` oraz 26,1 GiB w 50 katalogach `AL-WR-*`). |

## Nieprzetestowane

- Pełny `run.ps1` z instalacją runtime i wywołaniem `prune.py --apply` na prawdziwym `artifacts/`. `current_release.py --check` odrzuciło paczkę testową wyłącznie dlatego, że inna sesja zmieniała w tym czasie `src/Apps/AL.Desktop` (`OverlaySurface.cs`, `CommandPalette.cs`, `CommandsPanel.cs`, `AlDialogHost.cs`). Wydawca, SDK, mapa projektów i kontrakt hosta zgadzały się.
- Przycinanie `session-runtime` przy prawdziwych działających hostach sprawdzono tylko w podglądzie i na drzewach syntetycznych.
- Zmiana `publish.py` i `Release/*.py` zmienia skrót wydawcy, więc pierwszy start po wdrożeniu przebuduje paczkę raz. Zgodność hostów (`fingerprint()`) nie zależy od skrótu wydawcy.

## Uwagi o budowaniu na F:

Dwie pułapki środowiska, niezwiązane ze zmianą, zatrzymały próby ręcznej publikacji. Są opisane w [AGENTS.md](../../../AGENTS.md).

1. Bez `C:\Program Files (x86)\Microsoft Visual Studio\Installer` w `PATH` skrypt `findvcvarsall.bat` zapisuje komunikat o `vswhere` w ścieżce linkera i `link.exe` kończy się błędem `MSB3073`. Git Bash dodatkowo nie przekazuje zmiennej `ProgramFiles(x86)`.
2. `NUGET_PACKAGES` bez końcowego ukośnika psuje ścieżki `harfbuzz` w publikacji Desktop (`MSB3030`).

## Decyzje dla autora

1. Zatwierdzenie jednorazowego czyszczenia istniejących danych. Polecenia: `rtk proxy python -B tools/r02/prune.py --temp --temp-hours 6 --stage-hours 6` (plan), potem to samo z `--apply`. Katalogi bez działających procesów i starsze niż 6 godzin, 65 GiB na C:. Katalogi robocze innych sesji agentów mogą być jeszcze potrzebne.
2. Czy `F:\Build\AL\<zadanie>` też ma być przycinane. Narzędzie obsługuje to przez `--root`, ale zadania nie mają rozpoznawalnej struktury etapu.
3. Czy wpis `IT-*` ma pozostać chroniony bezterminowo.
