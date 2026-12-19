# AOT-01 — przyczyna invalid_json

14:15 UTC. [Pierwszy przebieg](attempt-01/report.json) na Windows Sandbox bez wykrywalnego .NET zwrócił invalid_json w obu przypadkach. SHA-256 zgodny z przypiętym EXE. Klient WindowsSandboxClient pozostał przez chwilę po zakończeniu launchera, po czym potwierdzono brak obu procesów.

Hipoteza. Windows PowerShell 5.1 może dodać preambułę przed bajtami UTF-8 przy otwieraniu przekierowanego StandardInput. EXE czyta Console.In, więc znaczenie ma również domyślne kodowanie wejścia w gościu.

Przed zmianą programu uruchomić pomocniczy natywny EXE w tym samym gościu. Odczytać surowe bajty odpowiadające zapytaniu 80×24 oraz systemowe kodowanie. Porównać uruchomienie skryptu wejściowego bez zmiany kodowania i z jawnym UTF-8 bez BOM na wejściu konsoli w procesie testowym. W obu wariantach odczytać wynik oryginalnego EXE i zachować raporty. Zaliczenie diagnostyki wymaga rozpoznania przyczyny na podstawie różnicy w danych lub odrzucenia hipotezy przy identycznych bajtach. Wariant potwierdzający zachowanie powtórzyć na osobnym świeżym obrazie bez narzędzia diagnostycznego i z takim samym SHA EXE. Nie interpretować podmiany aplikacji jako kontroli pierwszego pomiaru.
