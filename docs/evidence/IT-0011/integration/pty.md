# T7, T8, S7 i S8 · integracja PTY

Koordynator, 18 grudnia 2026 UTC. Zależności K6, K7, T6, P7 i program S7. Windows 10.0.19044.0, x64, .NET SDK 10.0.403. Każda próba uruchamia własną generację i używa wyłącznie powłok testowych. Program nadrzędny kończy własny proces hosta przy błędzie. Nie zapisujemy surowego ekranu i treści poleceń użytkownika. Logi zawierają skróty programów.

```powershell
rtk proxy python -B tools/r02/probe.py $bundle terminal
rtk proxy python -B tools/r02/probe.py $bundle ownership
```

## Wykrycie utraty informacji o buforze

Oczekiwano przełączenia DECSET 1049 i powrotu do poprzedniego obrazu, także po zmianach wymiarów. Pierwszy timeout w [q01](q01-terminal.log) po sześciu resize. W [q02](q02-terminal.log) host miał tekst ALT SCREEN BEGIN przy offsecie 4565, brakowało sekwencji DECSET i flagi Alternate. To odpowiada [opisowi działania historycznego ConPTY](https://github.com/microsoft/terminal/issues/381). Nie wnioskujemy o stanie bufora z samej treści ani wyczyszczenia ekranu.

[Microsoft.Windows.Console.ConPTY 1.25.261109001](https://www.nuget.org/packages/Microsoft.Windows.Console.ConPTY/1.25.261109001), MIT, [podpisy NuGet](nuget-conpty.log). SHA-256 pakietu 3d77f535df848e44225c2a8912ac844fecb23f3057732b639f3034b587496f09. Nagłówek [ConPTY](https://github.com/microsoft/terminal/blob/main/src/inc/conpty-static.h) opisuje funkcje o prefiksie Conpty. Zmiana samego DLL w [q03](q03-terminal.log) pozostawiła błąd. W [q04](q04-terminal.log) do tej samej publikacji dodano wyłącznie x64/OpenConsole.exe z tego pakietu. Pojawił się DECSET z prawidłowym stanem ekranu. [q05](q05-terminal.log) potwierdza wynik po jawnej konfiguracji ConptyRequiresx64Host. [Adapter](../../../../src/AL.Terminal/ConsoleBackend.cs) pilnuje obu skrótów przed stworzeniem PTY.

## Wynik po zmianie

- [q06](q06-terminal.log). Pierwsza krótka kontynuacja 528 → 850, 36 zmian, 6 resize. Wersja ekranu alternatywnego 908, po luce 263109. Ekran główny powrócił przy 263167. Po kolejnej luce stan 525365 zawierał 100 wierszy historii. Nowe wejście przesunęło offset do 525422. Porównanie dwóch klientów obejmuje pozycję i widoczność kursora, tryby, każdy ciąg znaków, styl, szerokości i historię. Klient porównawczy żąda pełnego stanu z offsetem −1.
- [q07](q07-terminal.log) i [q08](q08-terminal.log) powtarzają oba przepełnienia po poprawie anulowania wejścia. Oba kończą oba procesy. [T9 q07](q07-ownership.log) i [T9 q08](q08-ownership.log) dają po 8 zwycięzców w 8 rundach.
- [Próba jednostkowa](terminal-unit-01.log) obejmuje także podział UTF-8 i VT co bajt. W uruchomionym terminalu ConPTY może łączyć porcje przed odczytem. [Program testu](../../../../tests/Integration/AL.SessionProbe/TerminalChecks.cs) nie zakłada stałych granic pakietów. Pierwszy błąd przerywa scenariusz i zgłasza etap lub indeks różnicy.

Próby q01–q08 to eksperymenty rozwojowe. Do oceny wydania potrzebne są te same scenariusze na wspólnej przypiętej publikacji.
