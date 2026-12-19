# Avalonia G1 · rama okna i rzeczywista karta PowerShell

19 grudnia 2026. **G1 przyjęta dla badanej paczki Windows x64** `artifacts/AVALONIA-G1-final`. [Pełna regresja](regression/summary.json) przeszła 8/8 bez pomijania. Manifesty obejmują 20 plików [app](app.json), 33 pliki [lab](lab.json) oraz [źródła publikacji](inputs.json).

Pusta natywna rama ma pasek kart, wybór profilu przy **+**, własne przyciski okna, ekran startowy i wskazanie celu klawiszy. App zaczyna bez uruchomionej powłoki. Terminal, sesje i uruchamianie powłoki przechodzą przez istniejącego właściciela, klienta i kontroler. Układ zachowuje dotychczasowe akcje palety, Commands, motywów i przeglądu.

| Stan | Makieta 1920 × 1050 | Windows Native AOT 1920 × 1050 |
| --- | --- | --- |
| Pierwszy start | [HTML](mockup-first-run-1920.png) | [Avalonia](regression/preview/g1-first-run.png) |
| Karta PowerShell | [HTML](mockup-focused-1920.png) | [Avalonia](regression/preview/g1-focused.png) |

Porównanie potwierdza zwartą górną ramę, proporcje pustego ekranu, skupiony terminal bez bocznych widoków i czytelny cel wejścia. Po pierwszej próbie wizualnej poszerzono główny przycisk i ukryto tekst zastępczy renderera pod ekranem powitalnym. W natywnej ramie aktywna karta zawiera również PID. Ekrany wielu paneli, inspektora i Ask AL pozostają w kolejnych przyrostach grafu.

Próba `preview` na rzeczywistym hoście sprawdziła:

- maksymalizację pustego okna, przejście F11 do pełnego ekranu i powrót,
- użycie przycisku **+**, wybór dostępnego PowerShell 7 i wyjście Unicode `G1-REAL-POWERSHELL-Żółć` narysowane przez prawdziwy terminal,
- zmianę siatki PTY po zmianie rozmiaru okna,
- odłączenie karty, ponowne dołączenie przez przegląd jako obserwator, ten sam PID, jawne przejęcie i ponowne wejście,
- potwierdzone zakończenie sesji i wyjście zaobserwowanego procesu.

Testy Desktop Release i sześć testów makiety przeszły. Osobna [próba odzyskiwania okna](window-recovery.txt) potwierdziła Unicode, zmianę rozmiaru, nadrobienie luki, przywrócenie ekranu głównego i Ctrl+C. Symulacja DPI wąskiego widoku sprawdziła przy 740 × 440 DIP trzy dostępne karty przy 100%, 150% i 200%. Próba Native AOT używała zdarzeń Avalonia i obrazów z drzewa kontrolek. Fizyczna obsługa klawiaturą i przenoszenie między monitorami o różnych DPI czekają na osobny odbiór. W G1 nie zapisano pomiaru czasu pierwszej klatki.

CodeGraph zsynchronizowano przy wykrytych zmianach. Eksploracja w głównym `src/` powiązała wybór profilu i aktualizację kart, a analiza wpływu motywu wskazała `InitTheme`, `CommitTheme` i `ChooseTheme`. Indeks obejmuje również zagnieżdżoną kopię projektu, więc podawane ścieżki sprawdzono w głównym drzewie. Jedną relację między częściami `TerminalWindow` potwierdzono w listingu źródła i próbie uruchomieniowej.

Dalszy krok to M4–M9 i G2. Panele, przegląd i inspektor oraz polecenia można rozwijać w oddzielnych zadaniach z jednym koordynatorem. [Pełny graf](../../plans/AVALONIA-MOCKUP-FLOW.md)
