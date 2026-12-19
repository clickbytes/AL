# IT-0008B · CG05 i CG06 · gotowość próby na AL

2026-12-18 · **Brak indeksu AL. CG05 i CG06 na rzeczywistym grafie pozostają NOT RUN.** [Wynik](absent.json) to NO_INDEX, kod 3, bez wywołań CodeGraph i bez punktacji. Drugi odczyt zwrócił identyczne bajty. Nie tworzono ani nie synchronizowano indeksu. Nie sprawdzano innych repozytoriów.

[Plan](plan.md), [wzorzec](oracle.json) i [skróty przed pomiarem](frozen.json) obejmują 17 metod w dwóch plikach z IT-0007 oraz odrębną ścieżkę do testu IPC. [Manifest](manifest.json) identyfikuje działające wersje, kod narzędzia, pliki CLI i publikacje.

## Sprawdzone lokalnie

- [FrameTests](../../../../tools/CodeGraphCheck/tests/FrameTests.cs) kompiluje rzeczywisty [Frames.cs](../../../../spikes/AL.IpcProbe/Frames.cs). Metoda RejectsInvalidLengths wywołuje CheckFailures w wierszu 10. Weryfikuje zbyt dużą i uciętą ramkę, odrzucenie zerowej i ujemnej długości oraz przyjęcie dokładnie 512 B. [Kompilacja](frame-build.log) i [uruchomienie](frame-result.log) zakończyły się poprawnie. Nie testowano tym sposobem opóźnień ani przeciążenia całej sesji.
- [Kontrole](guard-tests-03.log) przeszły 11/11. Brak katalogu wstrzymuje wywołania. Pusty katalog tymczasowy bez bazy jest odrzucany. Dodatkowe przypadki obejmują niezgodność znaczników czasu, zmiany oczekujące, grupy przeciążeń, obcięcie, niepełne krawędzie, zmianę statusu zadania i niezgodność listy affected. W [pierwszym uruchomieniu](guard-tests.log) błąd składni wyrażenia w teście zmiany czasu spowodował TypeError. Poprawiono test i [powtórzono](guard-tests-02.log) przed rozszerzeniem kontroli.
- [CLI SoftwareGraph](sg-build.log) był prawdziwym procesem .NET. Odpowiedzi imitujące CodeGraph dostarczał [kontrolowany program](../../../../tools/CodeGraphCheck/tests/driver.py). Poprawne przyjęcie symulowanego MATCH i odrzucenie niezgodności potwierdzają tylko działanie kontraktu na tych danych.

## Próba pozytywna

[Skrypt](../../../../tools/CodeGraphCheck/check.py) ustala katalog AL względem położenia narzędzia. Dla istniejącej bazy sprawdza lokalne isInitialized z paczki 1.6.7 przed użyciem CLI, aby zwykłe wyszukiwanie katalogu nadrzędnego nie zastąpiło brakującego indeksu. Odpytuje status przed i po serii. Niezgodność lastIndexed, zmiana źródła lub niepełny stan nie pozwalają zatwierdzić całości. Ślad zapisuje operację, kod, czas, rozmiary i SHA-256 stdout. Wykonanie wymaga stabilnego katalogu przez całą próbę.

**CG05.** Zadanie AL/task/R00-transport i nazwa CheckFailures są przekazane ręcznie. [Porównanie](../../../../tools/CodeGraphCheck/suggestion.py) wymaga zgodności query, callers, impact i suggest. Oczekuje dokładnej lokalizacji testu, jego bezpośredniego wywołania, zgodnego lokalnego ID celu oraz zgodności pełnej listy affected. Status zadania ma pozostać PLANNED z pustą listą dowodów. Sama sugestia nie potwierdza testu.

**CG06.** [Walidator par](../../../../tools/CodeGraphCheck/bindings.py) stosuje [skorygowany wzorzec](../../IT-0007/cg/gold-erratum.json). Wywołuje callees z filtrem pliku, rozdziela grupy przeciążeń po ID źródła krawędzi i porównuje zbiory par dla relacji calls. Oczekiwane TP/FP/FN to 8/0/0. Odpowiedź niepełna lub brak definicji oznacza PARTIAL, a kompletna odpowiedź z błędnymi parami oznacza FAIL. Nie podstawia się wyników Roslyn, reguł nazw ani symulacji.

## Odtworzenie

PowerShell 7 z katalogu AL. Domyślna paczka CLI leży pod %APPDATA% w instalacji npm opisanej w [CG00](../../IT-0001/cg/provenance.md). Parametr --bundle przyjmuje alternatywną ścieżkę do zaufanej paczki codegraph-win32-x64. Nie przekazywać niezaufanego programu ani DLL.

~~~powershell
$art = "$env:TEMP\AL-CG08B-$([guid]::NewGuid())"
$probe = 'tools/CodeGraphCheck'
rtk proxy dotnet publish "$probe/tests/FrameTests.csproj" -c Release --artifacts-path $art
rtk proxy dotnet "$art/publish/FrameTests/release/FrameTests.dll"
rtk proxy dotnet publish tools/SoftwareGraph/SoftwareGraph.csproj -c Release --artifacts-path $art
$dll = "$art/publish/SoftwareGraph/release/SoftwareGraph.dll"
rtk proxy python -B "$probe/verify.py" $dll
rtk proxy python -B "$probe/check.py" --softwaregraph $dll
~~~

Kod 0 z check.py wymaga potwierdzenia obu części na pełnym indeksie. Kod 3 oznacza brak katalogu indeksu. Kod 1 wymaga sprawdzenia przyczyny w odpowiedzi. Po udostępnieniu przez użytkownika indeksu tej wersji AL powtórzyć ostatnie polecenie i zachować odrębny wynik z czasem i skrótami. Nie zmieniać pierwotnego wyniku NO_INDEX.
