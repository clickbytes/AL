# IT-0006 · SG06 i CG05 — sugestie z CLI

**2026-12-18. PASS dla kontraktu symulowanego i rzeczywistego braku indeksu.** Dodatnia próba na rzeczywistym indeksie AL pozostaje NOT RUN, SG06 pozostaje otwarte. [Plan](../plan.md), [kontrakt CLI](../../IT-0004/cg/results.md) i [wersja paczki](../../IT-0001/cg/provenance.md).

## Obserwacja w AL

[CodeGraph 1.6.7](no-index.json) zwrócił z `status --json` kod 0 i `initialized=false`. Adapter odpowiedział NO_INDEX bez uruchamiania query lub impact. Nadal dostępne są treść §13/R00 pkt 5, zależności R00-transport i IPC-01. Katalogu `.codegraph` nie było przed i po próbie. Wartość czasu w poleceniu jest syntetyczna i przy braku indeksu nie jest porównywana.

W zainstalowanym `lib/dist/bin/codegraph.js` odczytano otwarcie status w trybie `readOnly` (wiersz 891). Query i impact używają `openIndexToRead` (1086, 1994), które ustawia `readOnly: true` (249–256). Adapter nie zleca tworzenia ani synchronizacji indeksu. Program i opcjonalny skrypt wybiera operator, podając pełne ścieżki do zaufanych plików. Nie pochodzą z treści zadania. Nie ma pośrednictwa powłoki.

## Kontrolowane odpowiedzi

Ręczny graf dla [przykładu](fixture/src/Channel.cs) ma jedną oczekiwaną krawędź. [RejectsOversize](fixture/tests/ChannelTests.cs) wywołuje Send z 17 znakami przy limicie 16. Operator wskazuje symbol `Send` dla R00-transport. [Symulowany wynik](simulated-match.json) wskazuje jedną metodę w pliku testowym. Weryfikacja miejsc w kodzie objęła ścieżkę, numer wiersza i nazwę. Nie kompilowano przykładu ani nie uruchamiano sugerowanego testu.

[Testy](../../../../tools/SoftwareGraph/verify_suggestions.py) uruchamiają oddzielne [procesy kontrolne](../../../../tools/SoftwareGraph/fake_codegraph.py). Prawdziwe są wezwania procesu, przekierowanie strumieni i przekroczenie czasu. Dane indeksu są syntetyczne. Testy zakończyły się powodzeniem w 4/4 grupach. W każdym raporcie zadanie pozostało PLANNED z pustą listą dowodów. Regresje po kompilacji Release bez ostrzeżeń dały 16/16 i 3/3.

| Wejście | Odpowiedź |
|---|---|
| Jeden zgodny symbol i pasujący cel impact | MATCH, jedna sugestia, kolejność status → query → impact → status |
| Brak indeksu, pusta tablica, wieloznaczność | NO_INDEX, EMPTY, AMBIGUOUS |
| Inna data, zmienione pliki, niezgodny węzeł, obce pole file w impact, zmiana po impact | STALE, brak sugestii |
| Przebudowa, nieznane ostrzeżenie lub pendingRefs > 0 nawet przy complete | PARTIAL |
| Komunikat obcięcia na stderr, flaga impact albo przepełnienie bufora | TRUNCATED |
| Zły JSON, przekroczenie czasu, brak komendy | INVALID_RESPONSE, TIMEOUT, UNSUPPORTED |
| Kod procesu 7 albo brak pliku programu | TOOL_ERROR |
| Rozbieżność SHA-256 START.MD z SG00 albo względna ścieżka programu | Kod 1 przed uruchomieniem procesu CLI |

## Odtworzenie

Z katalogu AL na Windows użyto .NET SDK 10.0.403. Wymagany jest Python, a dla ostatniego polecenia zainstalowana paczka win32-x64. Kod 0 narzędzia SoftwareGraph oznacza dostępność raportu zadania. Stan adaptera odczytuje się z `result.impact.status`.

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-SG06-check"
$cli = "$env:TEMP/AL-SG06-check/bin/SoftwareGraph/release/SoftwareGraph.dll"
rtk proxy python tools/SoftwareGraph/verify_suggestions.py $cli
rtk proxy python tools/SoftwareGraph/verify.py $cli
rtk proxy python tools/SoftwareGraph/verify_containment.py $cli
$cg = "$env:APPDATA/npm/node_modules/@colbymchenry/codegraph/node_modules/@colbymchenry/codegraph-win32-x64"
rtk proxy dotnet $cli suggest START.MD docs/evidence/IT-0001/sg/reference.json AL/task/R00-transport . Send 2026-12-18T00:00:00.000Z "$cg/node.exe" "$cg/lib/dist/bin/codegraph.js"
~~~

## Ograniczenia i decyzja

[Proces](../../../../tools/SoftwareGraph/Adapters/CliProcess.cs) czyta stdout i stderr oddzielnie. Limit wynosi 2 sekundy na komendę, 2 000 000 znaków stdout i 16 384 znaków stderr. Dla zakończonych wywołań mieszczących się w buforach zapisujemy kod wyjścia, diagnostykę i SHA-256 tekstu stdout kodowanego w UTF-8. Limit query to 10. [Adapter](../../../../tools/SoftwareGraph/Adapters/CodeGraphReader.cs) sprawdza projekt i stan indeksu, nazwę, ścieżkę, rodzaj, linię i lokalny identyfikator celu. Porównanie `lastIndexed` ze wskazanym czasem i sprawdzenie zmian nie potwierdzają SHA konkretnego commitu ani atomowego odczytu. Brak takiej gwarancji pozostaje ograniczeniem.

[Wybór kandydatów](../../../../tools/SoftwareGraph/CodeSuggestions.cs) zależy od interfejsu odczytu wpływu. Stosuje prostą regułę ścieżki `tests/` lub końcówki `Tests.cs`. Może pominąć test albo wskazać funkcję pomocniczą. Zmiana adaptera nie wymaga zmiany oceny dowodów. Przed decyzją CG07 sprawdzić, czy na dopuszczonym indeksie rzeczywisty wynik odtwarza tę samą krawędź, oraz rozstrzygnąć powiązanie indeksu z wersją źródła.
