# IT-0011B · motywy i okno

19 grudnia 2026 · B0 i B4 zaliczone w zakresie AOT i symulowanego skalowania Avalonia. [Pomiar bazowy](baseline.md).

Z trzech wariantów wybrano zwarty pasek. Boczna nawigacja zajmowałaby dodatkowe kolumny. Dwurzędowy nagłówek zajmowałby dodatkowy wiersz przy każdej szerokości. Pasek pozostawia przegląd jako widok opcjonalny. Zakładki, paleta i pełny ekran zachowują dotychczasowe skróty.

Osiem motywów jest częścią paczki. Selektor dostępny z paska i palety zmienia wygląd na żywo. Apply zachowuje wybór dla okna, Cancel i Escape cofają podgląd. Zmiana kolorów domyślnych terminala zależy od informacji o roli koloru. Host zapisuje rolę w istniejącym polu Style. W danych starszych hostów RGB pozostaje podstawą rysowania. Jawne RGB i kolory ANSI rozpoznane przez host zachowują wartości przekazane przez host, także przy odwróceniu kolorów. Historia tekstowa używa kolorów motywu.

## Dowody

| Próba | Wynik |
|---|---|
| Paczka AOT | PASS · `artifacts/IT-0011B/app`, 18 z 18 plików zgodnych z [manifestem](app.json) |
| `--self-test` | PASS · [syntetyczne piksele](self.json) |
| `--probe` | PASS · [PowerShell i CMD](live.json) |
| `--preview` na paczce lab | PASS · dwie karty, Overview, paleta, odłączenie bez zamknięcia procesu, osiem podglądów, Cancel i Apply. Ten sam proces hosta, ID sesji, epoka i prawo do pisania. Drugi klient zachowuje obserwację. Polecenie po zmianie motywu dostaje potwierdzenie. [Zrzut Midnight](workspace.png) |
| Kontrast kolorów motywu | Sprawdzone pary tekst/powierzchnia, tekst/tło, tekst drugorzędny/powierzchnia, akcent/zaznaczenie i tekst/zaznaczenie. Minimum 4,71:1. Próba dotyczy kolorów motywu w tych parach. |
| Testy .NET | PASS · stan kart, kolejność i filtr palety, role kolorów identycznych liczbowo, odwrócenie i istniejące dane protokołu |

Aby odtworzyć próbę, uruchom skrypt publikacji z `--tests` w nowym katalogu. Z katalogu lab ustaw `AL_SESSION_INSTANCE` na nowy GUID i uruchom `AL.Desktop.exe --preview <nowa-ścieżka.png>`. Test programowo generuje zdarzenia okna. Próby na wielu monitorach i różnych DPI oraz porównanie WGC pozostają otwarte. Pamięć prywatna okna osiągnęła 100,14 MiB przy celu 100 MiB. Powtórzenie pomiaru jest zadaniem diagnostycznym. Próby Avalonia zaliczyły 100%, 150% i 200% przy 740 × 440 DIP. Natywne przejście między monitorami ma status NOT RUN. Pełne porównanie wydajności pozostaje otwarte. [Skalowanie](dpi.md). [Pomiary](perf.md).

## Powiązane prace

D1 · PASS na Windows w testach integracyjnych katalogu powłok. Host zwraca dostępne ID w kolejności pwsh, powershell, cmd. Desktop zachowuje tę preferencję dla zgłoszeń starszych hostów Windows. Dla list zawierających inne ID respektuje kolejność dostawcy. Zmiana D1 weszła do źródeł po utrwaleniu paczki B4. Preferencje użytkownika i test całego profilu pozostają w D2 i D3.

Audyt C1–C3 wskazuje oddzielną tożsamość widoku, menu karty i kontrolę epoki aktywacji przy opóźnionym wklejeniu oraz zmianie rozmiaru. Scenariusz do odtworzenia obejmuje przejście A → B → A przy tym samym prawie do pisania i trzy karty w dwóch oknach.
