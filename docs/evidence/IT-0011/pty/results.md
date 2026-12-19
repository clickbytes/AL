# IT-0011 · adapter ConPTY

## Podział odpowiedzialności

- `ShellProcess` rozpoznaje dwa klucze powłok. `powershell` uruchamia systemowy Windows PowerShell z `-NoLogo -NoProfile`, a `cmd` uruchamia systemowy CMD z `/d /q`. Brak pliku daje komunikat z nazwą i oczekiwaną ścieżką. Każda sesja ma własne ConPTY i Job Object.
- `ShellProcess` ustawia limit dwóch procesów, 384 MiB pamięci zadeklarowanej i twardy limit CPU 5%, zgodnie z próbą R00. Windows przypisuje proces do Job Object w chwili tworzenia przez atrybut `JOB_LIST`. Powłoka pozostaje zawieszona do odczytu czasu startu. Zamknięcie ostatniego uchwytu job kończy jej drzewo, także po przerwaniu właściciela.
- `ConsolePipes` tworzy uchwyt ConPTY i dwa kierunki komunikacji. `TerminalSession` zarządza ich życiem, szereguje wejście, obsługuje zmianę rozmiaru i drenuje wyjście niezależnie od klienta. Rozmiar jest ograniczony do 1–240 kolumn i 1–100 wierszy. Broker może użyć `HasExited` przy ocenie, czy sesja powinna powstrzymać zakończenie właściciela po okresie bezczynności.
- `TerminalScreen` utrzymuje jeden silnik VT na sesję. Migawka atomowo zawiera siatkę, kolory, kursor, aktywny bufor, tryby klawiszy kursora i wklejania oraz do 100 wierszy historii głównej. Offset uwzględnia przeczytane bajty oraz zmianę rozmiaru. Adapter zachowuje maksymalnie 65 536 bajtów i 1024 wpisy. Od znanej granicy wpisu zwraca ciąg dalszy oraz pełną migawkę. Przy przekroczeniu granicy retencji lub niezgodnym offsecie zwraca pełną migawkę z flagą luki. Początkowa migawka używa kursora `-1`.

## Odtworzenie

Próby wykonano na Windows x64 z SDK .NET 10 i przypiętym `Devolutions.Terminal.Core.dll` z pakietu 2027.1.0. Pozyskanie pakietu opisuje [IT-0008C](../../IT-0008C/detach/reproduce.md).

```powershell
if ((Get-FileHash -LiteralPath $core).Hash -ne 'FE00C8D7510E1FDAC396E24C48FB263823692A4D0E26304C35B34C8E021D3911') { throw 'core' }
rtk proxy dotnet run -c Release --project tests/Unit/AL.Terminal.Tests "-p:CorePath=$core"
```

Wyniki jednego przebiegu

```text
PASS fragmented VT, UTF-8, RGB, wide cells, modes, history, short replay and change-entry limit
PASS isolated shells and resize 244->245, history 100, gap at 250287
PASS Ctrl+C interrupts the loop and the shell accepts fresh input
PASS disposing CMD ends its process while PowerShell stays alive
PASS owner crash ends the confirmed live shell and its descendant
```

Offsety zależą od porcjowania wyjścia ConPTY. Test wstrzykuje VT i UTF-8 bajt po bajcie do adaptera siatki, którego używa sesja. Odtwarza krótki odcinek z wpisem zmiany rozmiaru w drugim silniku i porównuje wynik z migawką właściciela. W próbie awarii nadzorca otwiera uchwyty aktywnej powłoki i jej potomka przed przerwaniem właściciela, a następnie czeka na sygnał zakończenia obu procesów.

## Granice wyniku

Limit dwóch procesów pozwala powłoce utrzymywać jednego potomka. Anulowanie zapisu działa podczas oczekiwania na dostęp do wejścia. Rozpoczęta operacja synchroniczna na potoku kończy się wraz z zapisem lub zamknięciem ConPTY. Adapter przyjmuje sekwencje wejścia zakodowane przez klienta. Automatyczne odpowiedzi silnika VT, takie jak DSR, nie są obecnie przesyłane do ConPTY. Autoryzacja IPC, awaria GUI i pomiary wydajności wymagają osobnych prób.
