# IT-0003/AL/01 — PTY-01

**PASS w zakresie interakcji.** Na starcie nie było prototypu ConPTY. Zgodnie z [planem](../plan.md) sprawdzono dwa jednoczesne procesy na dwóch konsolach. Odczyt każdej rury działał na osobnym wątku, sterownik pisał niezależnie. Obie próby opublikowanej wersji managed zakończyły się bez zawieszenia. Wynik uzasadnia użycie tego prototypu do dalszej próby z Job Object. R00 pozostaje otwarte.

| Próba | PowerShell, PID / bajty | TUI, PID / bajty | Ostatni exit od startu scenariusza | Kody PS / TUI |
|---|---|---|---|---|
| [01](pty-01.json) | 14240 / 544 | 7708 / 888 | 438 ms | 0 / 0 |
| [02](pty-02.json) | 19224 / 547 | 19472 / 888 | 452 ms | 0 / 0 |

Windows 10.0.19044 x64, SDK 10.0.403, runtime .NET 10.0.14, PowerShell 7.6.6. Dwie kolejne próby funkcjonalne bez osobnej rozgrzewki. Czasy obejmują kroki od utworzenia rejestru zdarzeń do obserwacji wyjścia PowerShell. Nie mierzą opóźnienia renderowania. Dodatkowo podczas rozwoju 10/10 przebiegów z katalogu build przeszło bez pozostawienia badanych PID. Dla tej serii pomocniczej nie archiwizowano strumieni.

## Sprawdzone zachowanie

- **Wejście, UTF-8 i izolacja.** Rzeczywisty `pwsh -NoLogo -NoProfile -NoExit` z wyłączonym PSReadLine obliczał `PS-Łódźλ`. Testowe TUI w buforze alternatywnym czytało klawisze i wypisywało kolorową odpowiedź `TUI-REPLY-żółćΩ-80x25`. Oba znaczniki powstają w aplikacji, samo echo polecenia nie wystarcza do zaliczenia. Sprawdzono poprawność UTF-8 i brak znaczników drugiej sesji w pełnych strumieniach.
- **Resize.** Najpierw oba wywołania ResizePseudoConsole, potem obie odpowiedzi aplikacji z odczytu Console.WindowWidth/Height. PS 90×24 → 105×30, TUI 80×25 → 100×28.
- **Ctrl+C.** Bajt 0x03 w rurze wejściowej każdej sesji. Po `PS-BUSY` przerwano polecenie z 12-sekundowym Start-Sleep. W obu próbach prompt wrócił po 14 ms, następna komenda zwróciła `PS-RESUMED`, brak `PS-FINISHED`. TUI zgłosiło zdarzenie Console.CancelKeyPress dla ControlC i przyjęło dalsze wejście. Ctrl+Break, sygnały dla grup i odłączanie właściciela poza zakresem.
- **Exit.** TUI po `quit` potwierdza `BYE` i czeka na `confirm`, PowerShell kończy się przez `exit 0`. Sprawdzono sygnalizację obu uchwytów procesu i kody wyjścia, zamknięcie ConPTY i EOF obu odczytów. Po wyjściu programu dodatkowe Get-Process po zapisanych PID nie znalazło procesów. Ten ostatni odczyt jest pomocniczy, PID może zostać użyty ponownie.

## Odtworzenie

Z katalogu repozytorium w PowerShell 7 x64, używając zaufanego lokalnego pwsh.exe i apphosta z publish. Proces TUI ponownie uruchamia własny plik EXE, więc uruchomienie przez `dotnet plik.dll` nie jest obsługiwane.

```powershell
rtk proxy dotnet publish spikes/AL.PtyProbe -c Release --no-self-contained --artifacts-path "$env:TEMP/AL-Pty-w3"
rtk proxy "$env:TEMP/AL-Pty-w3/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe" "C:/Program Files/PowerShell/7/pwsh.exe"
```

Wymagane exit 0 i JSON `status=PASS`. Pola `Shell` oraz `Tui` są pełnymi, osobnymi strumieniami Base64. Do parsera VT przekazać bajty po dekodowaniu, bez konwersji nowych linii. Nie wysyłać surowych sekwencji do terminala. `Steps` zapisuje działania i obserwacje użytkownika testowego, `Milliseconds` czas względny, `OutputBytes` liczbę dotychczas odczytanych bajtów danej sesji. Dla obu archiwalnych prób sprawdzono punkt zmiany rozmiaru przed przerysowaniem. Po 114/117 bajtach PS (01/02) i 389 bajtach TUI zmienić wymiary, następnie podać pozostałe bajty. Odczyt przebiega asynchronicznie, więc w nowym przebiegu należy zweryfikować granicę. Czasy kroków nie odtwarzają opóźnień poszczególnych bajtów.

## Usterki, granice i dalsza praca

Przy przekierowanym stdout hosta pierwsza wersja odziedziczyła strumienie omijające ConPTY. Ustawienie STARTF_USESTDHANDLES z pustymi uchwytami w STARTUPINFOEX usunęło problem na tym systemie. Stały tytuł ogranicza ujawnianie ścieżek w OSC. Odczyt linii TUI zwrócił pustą wartość pomimo widocznego echa, dlatego TUI używa ReadKey. Szybkie zamknięcie bufora alternatywnego mogło ukryć ostatni rysunek, stąd potwierdzenie `confirm`. Kontrolowane dane testowe przejrzano po dekodowaniu. Nie archiwizować sesji użytkownika tym mechanizmem.

W [prototypie](../../../../spikes/AL.PtyProbe/) scenariusz Interaction jest odrębny od Driver, przechwytywania bajtów Capture, cyklu życia ConPty i uruchamiania przez ConsoleProcess. Do próby GOV dodać w miejscu tworzenia procesu start zawieszony, przypisanie do Job i dopiero potem wznowienie. Wymusić odmowę przypisania i sprawdzić brak wykonania kodu. Obecna wersja uruchamia proces od razu.

Limit zapisu wyjścia to 64 KiB na sesję. Przekroczenie oznacza błąd po opróżnieniu rury. Limit obserwacji to 7 s, wyjścia 5 s, opróżnienia 3 s, awaryjne zakończenie hosta po 45 s z kodem 124. Przy zwykłym błędzie prototyp kończy tylko swoje dwa procesy przez uchwyty. Awaryjne zakończenie hosta, sprzątanie drzewa, utrata klienta, ciągły duży strumień i izolacja zasobów pozostają niesprawdzone. Próba nie ocenia zgodności obrazu VT, AOT ani innych wersji Windows.
