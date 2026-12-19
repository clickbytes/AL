# IT-0012 R2 · usunięcie deklaracji rozmiaru fontu

Wynik PASS dla parsera i eksportu schematu. Zależności Desktop sprawdzono statycznie. W repozytorium nie było indeksu CodeGraph.

## Metoda

Skopiowano wyłącznie źródła i plik projektu AL.Commands oraz rzeczywisty katalog motywów Desktop do katalogu tymczasowego. Mały program .NET 10 użył `CapabilityRegistry.ForDesktop`, `AlcParser.Parse` i `ExportSchema`. Program porównał obecność identyfikatora oraz liczbę rekordów w JSON. Drugi przebieg różnił się usunięciem jednego wpisu `new(FontSize, CapabilityKind.Integer, ...)` z fabryki rejestru. Stałe identyfikatora i domyślnej wielkości zostały zachowane. `git diff --no-index` wykazał wyłącznie siedem usuniętych linii.

| Przebieg | `terminal.style.font.size` | `terminal.style.font.size = 16` | Schemat |
|---|---|---|---|
| Bazowy | `Read` | `Write` | 6 wpisów z rozmiarem fontu |
| Po usunięciu | `Unknown capability.` | `Unknown capability.` | 5 wpisów bez rozmiaru fontu, motyw nadal obecny |

W drugim przebiegu oba polecenia zakończyły się w parserze przed utworzeniem planu i wywołaniem dispatchera. Oba przebiegi zwróciły kod 0. Kopia i program próby znajdują się pod `%TEMP%\AL-R2-removal-bb2097e1-63a6-4d66-ba81-18ca6737cd3d`.

## Konsumenci deklaracji

- [Rejestr](../../../src/AL.Commands/CapabilityRegistry.cs) przekazuje `Entries` do [eksportu schematu](../../../src/AL.Commands/CapabilitySchema.cs). [Parser](../../../src/AL.Commands/AlcParser.cs) wymaga trafienia w `Find` przed utworzeniem planu.
- [Commands](../../../src/AL.Desktop/TerminalWindow.Alc.cs) czyta wpisy do podpowiedzi i parsuje przed podglądem oraz wykonaniem. Ten sam plik sprawdza deklarację, uprawnienie i zakres przed zastosowaniem rozmiaru. [Paleta](../../../src/AL.Desktop/TerminalWindow.Commands.cs) dodaje warianty rozmiaru pod warunkiem, że wpis istnieje. [Metryki](../../../src/AL.Desktop/TerminalGrid.cs) używają bazowej stałej 15 DIP, która pozostaje dostępna.
- Wpis jest oczekiwany w [próbie Desktop](../../../src/AL.Desktop/PreviewProbe.cs), [testach parsera](../../../tests/Unit/AL.Commands.Parser.Tests/Program.cs), [testach schematu](../../../tests/Unit/AL.Commands.Registry.Tests/Program.cs) i [testach dispatchera](../../../tests/Unit/AL.Commands.Registry.Tests/DispatcherChecks.cs). Test schematu porównuje eksport z [wygenerowanym plikiem](../../plans/IT-0012-capabilities.json).
- Deklarację opisuje [kontrakt R1](../../plans/IT-0012-R1.md). Odczyt i zapis identyfikatora są częścią [odbioru R6](../../plans/IT-0011B-IT-0015.md).

Próba nie uruchamiała zmodyfikowanego Desktop ani nie sprawdzała zachowania klawiszy w oknie. Wniosek o braku pozycji w palecie i podpowiedziach wynika z odczytu ich kodu.
