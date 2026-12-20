# Walidacja iteracji AL

W trakcie prototypowania uruchamiamy najkrótszą próbę, która dotyka zmienionej ścieżki. Po integracji uruchamiamy wspólną regresję na nowej, odseparowanej paczce Windows Native AOT. Próby funkcjonalne i pomiary wydajności mają oddzielne raporty, żeby kompilacja ani inne testy nie zmieniały warunków pomiaru.

## Sterowanie sesjami ModuleApps

Do [odbioru M0–M5](plans/MODULEAPPS-SESSIONS.md) użyj [procedury i wyników](evidence/IT-0011B/ModuleApps/results.md). Najpierw porównaj ramki v1, sprawdź rezerwacje, zapis CPU, utratę zdarzeń i zamykanie hosta. Na niezmienionej paczce sprawdź dwa okna, konflikty i przejście między wersjami. Prywatne kopie z klientem pomiarowym służą wyłącznie do porównań. Po zmianie narzędzia pomiarowego powtórz obie strony. Nie łącz wyników managed i AOT.

## Zmiana struktury lub kontraktów sesji

Zacznij od [przypiętego ModuleApps](../README.md#build-from-source). Zbuduj `AL.slnx` w Debug i Release, podając `-p:CorePath=<ścieżka do DLL>` i osobne `--artifacts-path`. Uruchom po jednym pliku EXE dla każdego z 13 projektów kończących się na `.Tests` oraz DesktopDpi. Zwykłe `dotnet test` nie uruchamia tych programów. Sprawdź `rtk proxy python -B -m unittest discover -s tools/r02` i [obydwie publikacje brokera](../src/Modules/AL.Runtime/README.md).

Przed przenosinami zachowaj zaufaną kopię tools/r02 dla starego etapu. [Procedura dwóch publikacji](../tools/r02/README.md#verify-two-independent-builds) wymaga osobnych katalogów z `--tests`. Porównaj czas startu właściciela i powłoki oraz postęp licznika. Zmiana ścieżek referencji nie powinna rotować hosta. Przy zmianie zaplecza potwierdź izolację i powrót przez klienta poprzedniej generacji. [Dowody z 19 grudnia](evidence/IT-0011B/refactor.md).

## Szybka pętla

| Zmiana | Próby podczas pracy |
|---|---|
| Okno, zakładki, podziały, klawiatura | AL.Desktop.Tests, w razie zmian układu DesktopDpi |
| Rejestr i ALC | AL.Commands.Parser.Tests i AL.Commands.Registry.Tests |
| Polityka rezerwacji | AL.ResourceAdmission.Tests |
| Żądania IPC, host i ConPTY | AL.SessionHost.Tests i AL.Terminal.Tests z przypiętą biblioteką Core |
| Wykrywanie CLI i wznowienie | AL.Discovery.Tests, AL.Discovery.Resume.Tests i próba trwałej rezerwacji w AL.Workspaces.Tests |
| Migawki i migracje | AL.Workspaces.Tests, w tym odtworzenie stanu po SQLITE_FULL |
| Python i weryfikatory | `rtk proxy python -B -m unittest discover -s tools/r02` |

Przykład uruchomienia szybkiej próby z katalogu AL.

~~~powershell
rtk proxy dotnet run --project tests/Unit/Apps/AL.Desktop.Tests -c Release
~~~

## Pełna regresja lokalna po integracji

1. Opublikuj paczkę z `--tests` w nowym katalogu. Zapisz manifest, wersję lub stan wejść i środowisko.
2. Uruchom syntetyczny render, rzeczywiste powłoki, regresję kart z Commands i zasobami, próbę Vim, próbę 2×2 zapis i przywracanie migawek SQLite oraz zatwierdzone uruchomienie lokalnego CLI. Każda próba ma własną instancję hosta. Zapisz kod wyjścia, raport i czas.
3. Jeżeli zmiana obejmuje własność sesji lub renderowanie, uruchom `tests/Integration/WindowRecovery/run.py` oraz odpowiednią próbę cyklu życia z `tools/r02`.
4. Gdy zmiana dotyczy limitów lub wydajności, zaplanuj osobny przebieg pomiarowy z aktualnym artefaktem. Zapisz parametry i przypadki skrajne. Prób nie uruchamiaj równolegle z kompilacją.

~~~powershell
$stage = Join-Path $env:TEMP ("AL-stage-" + [guid]::NewGuid())
$report = Join-Path $env:TEMP ("AL-regression-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/publish.py $stage --tests
if ($LASTEXITCODE -ne 0) { throw 'Native AOT build failed' }
rtk proxy python -B tools/r02/regression.py $stage $report
~~~

Skrypt sprawdza inwentarze aplikacji i lab przed uruchomieniem. Zapisuje raporty prób, wyjście i `summary.json`. Opcja `--omit` służy wyłącznie do jawnego ograniczenia próby starszej paczki. [Przebieg IT-0014 z pięcioma próbami](evidence/IT-0014/regression/summary.json). [Przebieg IT-0015](evidence/IT-0015/regression/summary.json) obejmuje również przywracanie migawki. Od IT-0016 test CLI obejmuje odmowę dla zmienionego odcisku oraz start zatwierdzonego programu fixture. Od IT-0017 ósma próba uruchamia osobno opublikowany worker z katalogu lab i sprawdza jego cykl życia przy działającej sesji terminala. Uruchamiaj wszystkie próby po zmianach w zachowaniu paczki. Testy jednostkowe uruchamiaj podczas implementacji, żeby wcześniej wykrywać regresje kontraktów. Próba rozszerzeń sprawdza też, czy przy ramce 64 KiB i wstrzymanym odczycie odpowiada oddzielna sesja CMD. Osobny test zapisu na potoku jest opisany w [dowodach R07](evidence/IT-0017/pressure.md). Paczka lab zawiera osobną niezgodną wersję workera. Sprawdź odmowę aktywacji i zwolnienie miejsca kilkoma kolejnymi próbami, a potem poprawny start. Szczegóły dokumentuje [przebieg cyklu życia R07](evidence/IT-0017/lifecycle.md). Próba rozszerzeń porównuje także oba umiejscowienia, przejęcie i zamknięcie sesji, wyjście terminala podczas handshake oraz limity Windows Job przy nakładających się okresach pracy. [Dowody umiejscowienia](evidence/IT-0017/placement.md). Ten sam przebieg otwiera też odrębny terminal z manifestu `session-provider` i sprawdza jego cykl życia oraz budżet. [Dowody providera](evidence/IT-0017/provider.md).

PASS dotyczy wykonanego scenariusza i wersji paczki. Test zależny od niedostępnego Vim, Sandbox lub środowiska Linux oznaczamy jawnie. Natywne mieszane DPI, urządzenia wejścia, odporność na pełny dysk i awarie systemu mają osobne próby. Przebieg wieloplatformowy opisuje dokładnie część uruchomioną na każdej platformie.

## Przy usterce

Zapisz pierwszy nieudany etap, raport i powiązany artefakt. Odtwórz usterkę najmniejszym scenariuszem, popraw przyczynę i powtórz próbę na nowej paczce. Zachowaj wcześniejszy wynik, żeby odróżnić błąd produktu od błędu próby. Zmiany w kryterium czekania wymagają wyjaśnienia, które stabilne zdarzenie ma zastąpić wcześniejsze oczekiwanie.

W dokumentacji przekazania zapisz ostatnią sprawdzoną paczkę i dokładny zakres nadal otwarty. To pozwala kontynuować prototypowanie i wykonywać testy bez ręcznego odtwarzania procedury.
