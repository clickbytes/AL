# IT-0008 · Devolutions Core · pusta kolumna przed 界

2026-12-18 · **Po powrocie do 12 kolumn obserwowany stan nie pozwala rozróżnić dopełnienia od wpisanej spacji.** W wersji 2027.1.0 dwie różne sekwencje prowadzą do identycznego wyniku dla wszystkich sprawdzonych właściwości. Automatyczne wycięcie spacji uszkodziłoby drugi przypadek.

## Co zachował silnik

[Plan](plan.md) i [skrót](attempt-01/plan.sha256) poprzedzają [próbę](attempt-01/00-snapshots.log). Oba wejścia podano przez Feed w UTF-8 bez końca wiersza. Kolejne wywołania Resize zmieniały tylko liczbę kolumn. Wyniki [powtórzenia](attempt-01/01-repeat.log) były identyczne dla wszystkich sześciu obserwacji. [Porównanie](attempt-01/compare.json) uwzględnia wyłącznie stan obserwowany, bez etykiety kroku i źródłowych bajtów.

| Szerokość | Wejście `abcde界fg` | Wejście `abcde 界fg` |
|---|---|---|
| 12 przed zmianą | Kursor (9,0), w (5,0) znak 界 | Kursor (10,0), w (5,0) U+0020 |
| 6 | Kursor (4,1), drugi wiersz ma LogicalOffset 5 | Kursor (4,1), drugi wiersz ma LogicalOffset 6 |
| 12 po zmianie | Kursor (10,0), w (5,0) U+0020 | Kursor (10,0), w (5,0) U+0020 |

Przy 6 kolumnach pierwsze dwa wiersze mają ten sam LogicalLineId 1, pierwszy ma Wrapped ustawione na true. **Tylko** `snapshot.Buffer.Lines[1].LogicalOffset` odróżnia przypadki. Komórki są już identyczne. GetVisibleText zwraca w obu wypadkach treść bez spacji przed 界. Po poszerzeniu oba odczyty zawierają spację, a wiersze znów mają LogicalOffset 0.

W obu końcowych siatkach komórka (5,0) ma Rune.Value 32, IsBlank true, DisplayWidth i StoredWidth 1, IsWideContinuation false, domyślne atrybuty i brak hiperłącza. Skrót SHA-256 uporządkowanego JSON stanu w obu przypadkach to `70484bceeb5774154e5108e0f1dcca9594fb63fbe383969127b623c1d56d6391`. [Weryfikator](../../../../spikes/AL.VtPadding/compare.py) porównuje także wszystkie wartości bezpośrednio, niezależnie od skrótu.

## Wniosek dla AL

Zachować wyjściowe bajty terminala wraz z kolejnością operacji resize i wymiarami. Siatkę traktować jako widok. Jeżeli kopiowanie lub eksport ma zachować logiczne odstępy po zmianach szerokości, potrzebna jest informacja o pochodzeniu komórki sprzed utraty rozróżnienia, aktualizowana także przy nadpisaniu i kasowaniu. W tej próbie można sprawdzić LogicalOffset przed poszerzeniem, ale dwa przykłady nie potwierdzają trwałości ani semantyki tego sygnału dla dowolnego terminala. Bez jednoznacznego pochodzenia zachować komórkę i oznaczyć ograniczenie eksportu. Ponowne odtworzenie tych samych bajtów i zmian szerokości w tym samym silniku może ponownie dać identyczną końcową siatkę.

Zakres [programu](../../../../spikes/AL.VtPadding/Program.cs) obejmuje współrzędne kursora, odczyt widocznego tekstu, serializowalne publiczne pola i właściwości bufora oraz TerminalSnapshot z historią. W tej próbie historia była pusta. Publiczne dane każdej komórki z GetRow porównano z odpowiadającą komórką migawki. Nie wnioskowano o stanie prywatnym, intencji użytkownika ani o innych wersjach biblioteki.

## Odtworzenie

PowerShell 7 z katalogu AL. Użyto środowiska [próby VT](../vt/attempt-01/13-host.log) i archiwum z [IT-0003](../../IT-0003/vt-alternative/results.md). Skrypt sprawdza jego SHA-256, kopiuje wyłącznie Core i źródła do świeżego katalogu TEMP, publikuje managed win-x64 i uruchamia porównywane sekwencje. [Manifest](manifest.json) zawiera skróty kodu i dowodów.

~~~powershell
$pkg = "$env:TEMP\AL-VTAlt0003\devolutions.terminal.control.2027.1.0.nupkg"
$trial = [guid]::NewGuid().ToString()
$log = "$env:TEMP\AL-VtPadding-$trial.log"
rtk proxy pwsh -NoProfile -File spikes/AL.VtPadding/run.ps1 -Trial $trial -Package $pkg > $log
if ($LASTEXITCODE) { throw "VT padding" }
rtk proxy python spikes/AL.VtPadding/compare.py $log
~~~
