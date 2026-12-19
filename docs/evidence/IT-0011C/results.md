# IT-0011C · próba interfejsu · 19 grudnia 2026

Na prośbę użytkownika przyspieszono część C1–C3, D i R3 przed B0. Domyślne okno jest zmaksymalizowane. Zakładki pozostają podłączone do właściciela, tylko aktywna odbiera obraz. Jedna karta na sesję w oknie. Ctrl+Shift+W odłącza, End session wymaga potwierdzenia. Przegląd pokazuje także sesje spoza kart. Paleta filtruje lokalne akcje, bez parsera ALC. Skróty opisuje [instrukcja](../../../src/AL.Desktop/README.md).

- [Widok terminala](workspace.png) z syntetycznym wejściem oraz [paleta](palette.png) w diagnostycznym oknie bez połączenia.
- Windows x64, Release. `dotnet run --project tests/Unit/AL.Desktop.Tests -c Release` zaliczone. `python -B tools/r02/publish.py <nowy-katalog> --tests` z przypiętą biblioteką. [Manifest app](app.json) zgodny dla 18 plików. [Próba --probe](live.json) zaliczona dla PowerShell i CMD.
- W katalogu lab ustawić AL_SESSION_INSTANCE na nowy GUID i uruchomić AL.Desktop.exe --preview z nową ścieżką PNG. PreviewProbe przeszedł na Native AOT. Dwie sesje, skróty przez zdarzenia Avalonia, przegląd, wyszukanie i wykonanie akcji, powrót z prawem pisania i odłączenie drugiej karty bez utraty sesji. Sprzątanie dotyczy sesji testowych.
- Dodatkowy lokalny test zarządzany w osobnym oknie diagnostycznym potwierdził F11 z 1040 × 680 do 1920 × 1080 i z powrotem oraz Escape w palecie. Test pomocniczy poza repozytorium. Nie sprawdzano fizycznej klawiatury, różnych DPI ani całej macierzy dwóch okien.

To częściowe wdrożenie. C4 i B4 pozostają otwarte. Następny krok B0 na tej wersji, porównanie do RC06, następnie motywy i próba trzech kart z przejęciem sterowania przez drugie okno. F11 jest zarezerwowany dla aplikacji. Do R3 pozostają konfigurowalne skróty i wspólny rejestr akcji.
