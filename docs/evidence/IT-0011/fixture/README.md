# IT-0011 PTY fixture — S6, S7, S8

## Budowa i uruchomienie

Wymagany .NET 10 SDK oraz runtime. Z katalogu repozytorium:

`powershell
dotnet build tests/Integration/TerminalFixture/TerminalFixture.csproj -c Release -o "C:\Users\ppotepa\AppData\Local\Temp\al-it0011-fixture"
`

Uruchom w istniejącym CMD (podaj pełną ścieżkę do własnego katalogu TEMP):

`cmd
"C:\path\to\al-it0011-fixture\TerminalFixture.exe" A
`

W istniejącym PowerShell:

`powershell
& "C:\path\to\al-it0011-fixture\TerminalFixture.exe" B
`

Dozwolone są wyłącznie tokeny A i B. Program nie uruchamia poleceń ani procesów potomnych. Baner podaje PID procesu i jego czas startu UTC. Komendy:

- size — zgłasza wymiary konsoli.
- key TEXT — odsyła tekst wejściowy.
- lt-enter / lt-leave — oddzielnie przełącza tryb ekranu alternatywnego; lt wysyła pełny cykl oraz ACK.
- count [n] — skończony licznik, n ograniczone do 1–100000.
- lood — stały tekst ASCII/CJK/e + łączący akcent oraz VT czerwony, zapisany i opróżniany bajt po bajcie (fragmentacja ograniczona do 27 bajtów).
- overflow — zapisuje 256 KiB w blokach po 4 KiB, bez opróżniania każdego bajtu.
- 	ick — emituje licznik co 300 ms; wpisz stop, aby zakończyć ten tryb.
- Ctrl+C — sprawdza przerwanie przez terminal; quit — czyste zakończenie.

## Dowody

Release build 2026-12-18: PASS, 0 ostrzeżeń, 0 błędów. Selftest tokenów A i B: PASS, 27 bajtów UTF-8, walidacja rekonstrukcji bajtowej i znacznika VT. Próba overflow tokenem A przez przekierowane wejście overflow, quit: wynik 262352 bajty pliku łącznie z banerem/ACK; zawartość 256 KiB danych zakończona OVERFLOW END 262144; SHA-256 całego wyjścia DFEC57CD83F928C79C80D11FEA1833620E5710DF29965AEC854431FBC33BAF0.

Próby build/selftest i przekierowanego overflow nie potwierdzają interaktywnego resize, Ctrl+C, renderowania VT, działania zegara podczas interakcji ani polityki przepełnienia historii PTY. Te punkty wymagają harnessu PTY i nie stanowią PASS PTY-01/02.