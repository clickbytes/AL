# AL’s Terminal

**Terminal Windows x64 · RC06 · R02 przyjęte lokalnie** · [Uruchomienie i obsługa](src/AL.Desktop/README.md) · [Odbiór R02](docs/evidence/IT-0011/gate.md) · [Pomiary](docs/evidence/IT-0011/perf/results.md) · [Broker R01](src/AL.Runtime/README.md) · [Roadmapa AL × ENTAGLE](docs/ROADMAP.md) · [Specyfikacja 1.4](START.MD)

[AL.Desktop](src/AL.Desktop/) otwiera okno Avalonia i obsługuje prawdziwe sesje PowerShell oraz CMD przez ConPTY. Oddzielny [AL.SessionHost](src/AL.SessionHost/) utrzymuje powłoki po zamknięciu lub awarii okna. W drugim oknie wybierz sesję, a następnie **Take control**. **End session** po potwierdzeniu kończy całe drzewo. Sesje pozostają w pamięci do końca życia właściciela lub logowania. [Podgląd z syntetycznym wejściem](docs/evidence/IT-0011/desktop/rc06-preview.png) · [Decyzje techniczne](docs/adr/R02.md).

Z katalogu AL w PowerShell uruchom lokalną paczkę. Przenoś cały katalog app i pozostaw go w miejscu, do którego inni użytkownicy nie mogą zapisywać.

~~~powershell
& ".\artifacts\IT-0011\app\AL.Desktop.exe"
~~~

[Powrót po zamknięciu okna](src/AL.Desktop/README.md) wymaga tej samej instalacji i działającego właściciela. Utrata właściciela, wylogowanie lub restart kończą sesje. W tej wersji limit dwóch procesów na sesję obejmuje powłokę i ogranicza wieloetapowe narzędzia programistyczne.

W [AL.Runtime](src/AL.Runtime/) działają dwa statyczne moduły i lokalny broker. Dostępne są polecenia status i measure w managed i Native AOT. [Raport IT-0010B](docs/evidence/IT-0010B/results.md) opisuje autoryzację, odzyskanie dostępności i test na czystym Windows. Sprawdź instalację poleceniem `AL.Runtime.exe diagnose ipc` oraz przeczytaj [zakres G1](docs/evidence/IT-0010B/gate.md). Diagnostyka AL.Runtime dotyczy brokera R01. Terminal ma osobny proces właściciela i osobny protokół.

[Osobna próba ConPTY](docs/evidence/IT-0008C/detach/results.md) utrzymała działającą powłokę przez 30 minut i 31 wizyt klientów. Po długich przerwach odzyskiwano ekran mimo brakujących bajtów historii. Utrata właściciela kończy drzewo. [Decyzja R00](docs/evidence/IT-0008C/gate.md) rozróżnia odmowę przydziału pamięci i wciąż przekroczony historyczny próg szczytu.

Równolegle w AL rozwijamy [SoftwareGraph](docs/SOFTWAREGRAPH.md) jako lokalny pilot nawigacji po wymaganiach, kodzie i dowodach dla ENTAGLE.

## Wznowienie pracy

PowerShell 7 z katalogu AL, .NET SDK 10 i RTK. Do kontroli zapisanych danych potrzebny jest Python 3.11 lub nowszy.

~~~powershell
$art = "$env:TEMP/AL-resume-$([guid]::NewGuid())"
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path $art
if ($LASTEXITCODE) { throw 'build' }
$cli = "$art/bin/SoftwareGraph/release/SoftwareGraph.dll"
$packet = rtk proxy dotnet $cli handoff . docs/handoffs
$code = $LASTEXITCODE
if ($code) { $packet; throw "resume exit $code" }
($packet | ConvertFrom-Json).brief
~~~

Zachowaj `$LASTEXITCODE` zaraz po komendzie handoff. W skrypcie wywoływanym przez inne narzędzie przekaż go dalej przez `exit $code` po wypisaniu wyniku. Sama powłoka PowerShell może zgłosić 1 zamiast natywnego kodu 3. W interaktywnej sesji wystarczy odczytać zmienną. Przy nieaktualnych danych skorzystaj z [ręcznego wznowienia](docs/evidence/IT-0011/results.md).

`CURRENT` potwierdza zgodność wejść bieżącego przekazania. Przy `STALE` lub `MISSING` narzędzie zwraca różnice i ukrywa notatkę. [Magazyn i kontrola publikacji](tools/SoftwareGraph/README.md) są lokalne i niepodpisane. [Próby wznowienia IT-0011](docs/evidence/IT-0011/handoff/results.md) i [wcześniejsze wyniki bez historii rozmowy](docs/evidence/IT-0008C/handoff/results.md) pokazują, jak odróżnić starszy zapis od właściwego punktu startu. Zachowuj zakończenia wierszy przy kopiowaniu źródeł.

## Sprawdzenie wyników

| Cel | Polecenie lub procedura |
|---|---|
| [R02, odtworzenie i kontrola dostawy](tools/r02/README.md) | `rtk proxy python -B tools/r02/verify.py --app artifacts/IT-0011/app` · bez lokalnych binariów pomiń opcję --app wraz ze ścieżką |
| R01 b9, publikacja, porównanie CLI i IPC, pamięć, Sandbox | `rtk proxy python -B tools/r01/verify_it10b.py` |
| Archiwum po zmianie kodu runtime | `rtk proxy python -B tools/r01/verify_it10b.py --archive` dla b9 i `rtk proxy python -B tools/r01/audit.py --archive` dla b4 |
| Wynik R00 po nowych próbach | `rtk proxy python -B docs/evidence/IT-0008C/review/combined-final.py` · [bramka](docs/evidence/IT-0008C/gate.md) |
| Historyczne IT-0008, w tym ówczesne OPEN i FAIL | `rtk proxy python -B tools/r00/audit.py` |
| Pełne testy SoftwareGraph, w tym start kontrolowanego drzewa | `rtk proxy python -B tools/SoftwareGraph/verify_all.py` · [zależności](docs/evidence/IT-0008/sg/results.md) |
| Publikacje i nowe pomiary AL | [Podstawowa seria](docs/evidence/IT-0008/al/results.md), [jedna sesja](docs/evidence/IT-0008/combined/results.md), [ponowienie alokacji](docs/evidence/IT-0008/retry/results.md) |
| Natywny EXE bez osobno zainstalowanego .NET | `rtk proxy python -B tools/aot-offline/replay.py` · [Windows Sandbox](docs/evidence/IT-0008B/aot/results.md) |
| Żywy terminal i zatrzymany odczyt danych | `rtk proxy python -B spikes/AL.LiveIpcProbe/replay.py` · [wyniki IPC](docs/evidence/IT-0008B/ipc/results.md) |

Kod 0 audytu oznacza zgodność danych, również tych z wynikiem FAIL. Polecenia powtórzenia obciążeń mają osobne warunki i ograniczenia. Do wznowienia pracy nie potrzeba indeksu CodeGraph.

## Gdzie szukać

- [Decyzje R01](docs/adr/R01.md) opisują brokera, limity, błędy i granice zaufania.
- [Rezerwacje zadań](tools/SoftwareGraph/Reservations/README.md) chronią przed zatwierdzeniem wyniku poprzedniej wersji.
- [Decyzje R00](docs/adr/R00.md) obejmują ConPTY, Job Object, właściciela, VT, transport i Native AOT.
- [CG07](docs/adr/CG07.md) wyjaśnia wybór odczytu przez CLI oraz warunki powrotu do SDK, forka i submodułu.
- [Porównanie przekazań](docs/evidence/IT-0008/handoff/results.md) opisuje test podjęcia pracy bez historii rozmowy.
- [Zasady projektu](AGENTS.md) obejmują koordynację, SOLID i SRP.
