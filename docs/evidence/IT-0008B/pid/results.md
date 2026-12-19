# IT-0008B · GOV-02 · historia własnych procesów

2026-12-18 · **Weryfikacja komponentu PASS. Odrzucenie starej pary po naturalnym recyklingu PID w tej próbie NOT RUN.** [Własny proces testowy](test-component.log) miał PID 17596 spoza historii. Bieżąca para została zaakceptowana, obie flagi dotyczące poprzedniej tożsamości pozostały fałszywe. Wynik późniejszej próby LiveIpcProbe należy oceniać oddzielnie.

## Zamrożona historia

[Plan](plan.md) · [72 źródła z SHA-256](sources.json) · [162 pary](history.json) · [manifest](manifest.json). Skrót SHA-256 history.json to `FE42F3A5A469631EF004F6B12916CC38AA05D03BB12B30D0B75EE7F4FB93D5EE`.

[Generator](../../../../spikes/AL.PidHistory/history.py) odczytuje wyłącznie wymienione raporty AL. Zawierają 72 procesy główne, 72 potomne, 10 właścicieli i 8 procesów zatrzymanych przed wznowieniem. Każdy ma zapisany kod wyjścia. W testach drzewa wymagana jest także zerowa liczba aktywnych procesów po zakończeniu. W próbach awarii wymagane są PASS, potwierdzenie życia przed awarią i pusta lista awaryjnych zatrzymań. Zachowano próby z niezaliczonym limitem pamięci, jeśli potwierdzono wyjście. To nie zmienia oceny GOV-03.

Identyfikatory wystąpiły w 158 różnych wartościach. Poniższe cztery powtórzenia wykryto **po zakończeniu obu procesów**. Same dane historyczne nie dowodzą, że aplikacja odrzuciła próbę użycia poprzedniej pary w chwili życia następcy.

| PID | Starszy FILETIME | Nowszy FILETIME |
|---:|---|---|
| 4056 | 134420725224355726 | 134420735209784775 |
| 18376 | 134420725224430025 | 134420743873866653 |
| 18404 | 134420743820195432 | 134420744038373838 |
| 21432 | 134420733043143030 | 134420734228205972 |

## Integracja i ograniczenia

Do projektu z [ProcessLease](../../../../spikes/AL.PtyProbe/ProcessLease.cs) dołączyć jedynie pliki `spikes/AL.PidHistory/*.cs`. [PriorIdentity](../../../../spikes/AL.PidHistory/PriorIdentity.cs) wybiera najnowszy ściśle wcześniejszy czas z identycznym PID. FILETIME jest ciągiem dziesiętnym, następnie liczbą Int64. [PidHistory.Observe](../../../../spikes/AL.PidHistory/PidHistory.cs) przyjmuje już posiadany uchwyt. Nie otwiera ponownie procesów, nie wysyła sygnałów i nie zamyka przekazanego uchwytu. Operacja w TryOperate odczytuje czas utworzenia. RejectedPrior wymaga odmowy bez wywołania operacji. AcceptedCurrent wymaga wykonania operacji z właściwym wynikiem.

Przed wnioskowaniem o recyklingu sprawdzić skrót wejścia oraz wszystkie trzy flagi i zgodność PriorCreated z historią. Sam komponent nie uwierzytelnia pochodzenia pliku. Zestaw dotyczy prób na tym samym hoście. Nie przenosić go między komputerami ani nie traktować przypadkowego PID z innego systemu jako dowodu ponownego użycia.

[Testy generatora](test-generator.log) sprawdziły powtarzalność bajtów, wymóg potwierdzonego wyjścia, poprawność czasów i wykrycie niepotwierdzonego sprzątania. [Kompilacja](build.log) i pojedyncze [uruchomienie](test-component.log) objęły także sześć syntetycznych kontroli na uchwycie procesu testowego. Pusta historia, aktualny i późniejszy czas nie wywołały fałszywego wykrycia. Starszy czas różniący się o jeden takt i historia mieszana zostały prawidłowo rozróżnione. Ułamek czasu odrzucono. Nie uruchamiano pętli procesów.

## Odtworzenie

PowerShell 7 z katalogu AL. Zapis wygenerowanej historii wymaga nowej ścieżki.

~~~powershell
$art = New-Item "$env:TEMP\AL-pid-$([guid]::NewGuid())" -ItemType Directory
$src = 'spikes/AL.PidHistory'
rtk proxy python -B "$src/history.py" "$art/history.json"
rtk proxy python -B "$src/tests/verify_history.py"
rtk proxy dotnet publish "$src/tests/IdentityTests.csproj" -c Release -r win-x64 --self-contained false --artifacts-path $art.FullName
rtk proxy "$art/publish/IdentityTests/release_win-x64/IdentityTests.exe" "$art/history.json"
~~~
