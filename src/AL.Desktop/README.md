# AL’s Terminal na Windows x64

Prototyp z IT-0011. Z katalogu głównego AL uruchom lokalną publikację.

~~~powershell
& ".\artifacts\IT-0011\app\AL.Desktop.exe"
~~~

Do uruchomienia paczki Native AOT wystarczy Windows x64 z obsługą ConPTY. Sprawdzoną konfigurację opisuje [raport integracyjny](../../docs/evidence/IT-0011/integration/pty.md). Przenoś cały katalog app wraz z AL.SessionHost.exe, session.images, bibliotekami i podkatalogiem x64. Jeśli masz same źródła, poniżej znajdziesz instrukcję budowania.

## Powrót do pracy

1. Wybierz **+ PowerShell**, **+ PowerShell 7** lub **+ CMD**. Lista zależy od zainstalowanych powłok. Sprawdź bieżący katalog przed wykonaniem polecenia.
2. Uruchom drugie okno z tej samej paczki i wybierz sesję z listy po lewej. **Observer** daje podgląd. **Take control** przenosi wpisywanie i zmianę rozmiaru do tego okna. Poprzedni klient traci sterowanie.
3. **Detach**, zmiana sesji lub zamknięcie okna zostawiają powłokę i jej procesy w tle. Otwórz ponownie ten sam program, wybierz sesję i użyj **Take control**. Działa to w obrębie tego samego katalogu, konta i logowania Windows.
4. Aby zwolnić zasoby, przejmij sterowanie i wybierz **End session**. Po potwierdzeniu host kończy powłokę wraz z drzewem procesów. Przed zamknięciem zapisz potrzebne dane. Host bez sesji i klientów wygasa po około pięciu sekundach.

**Awaria właściciela, wylogowanie lub restart systemu kończą procesy.** Brak odtwarzania po restarcie i trwałego archiwum. Nie podmieniaj działającej paczki. Test aktualizacji obejmuje zgodny, wcześniej dopuszczony obraz klienta obok istniejącego właściciela.

## Klawiatura i tekst

- Przeciągnij myszą, aby zaznaczyć tekst. Ctrl+C z zaznaczeniem lub Ctrl+Shift+C kopiuje. Ctrl+C bez zaznaczenia wysyła znak przerwania do powłoki.
- Kółko myszy i Shift+PageUp lub Shift+PageDown przewijają historię ekranu głównego. Historia jest ograniczona do 100 wierszy. Przy utracie zmian spoza bufora host może odtworzyć aktualny ekran i zasygnalizować „Some output was missed”.
- Ctrl+Shift+V lub Shift+Insert wkleja tekst. Aplikacja usuwa znaki sterujące, zachowuje podział na wiersze, zamienia tabulator na cztery spacje i sprawdza limit 8192 jednostek UTF-16. Wklejenie z końcem wiersza wymaga potwierdzenia, bo powłoka może wykonać polecenia.
- Działają m.in. strzałki, Home, End, Insert, Delete, PageUp, PageDown, F1–F12, Tab i Shift+Tab. Rozmiar siatki jest ograniczony do 240 × 100.

## Ograniczenia i diagnostyka

Powłoki pracują z uprawnieniami bieżącego konta. Używaj zaufanej publikacji w chronionym katalogu. Klient i host sprawdzają proces po drugiej stronie lokalnego potoku oraz skróty obrazów. Osoba mogąca modyfikować cały katalog może też zmienić listę dopuszczonych programów. Terminal trzyma ekran i historię w pamięci, bez zapisywania transkryptu na dysku. Osobną historię mogą prowadzić sama powłoka i programy w sesji.

- Limit wynosi osiem sesji i dwanaście połączeń klientów. Ochrona pojedynczego zadania Windows dopuszcza dwa procesy łącznie z powłoką, 384 MiB pamięci zadeklarowanej i 5% CPU. Rozbudowane narzędzia i potoki mogą się nie uruchomić.
- Przy utracie połączenia sprawdź kompletność paczki i wybierz **Connect**. Po przekroczeniu czasu zapisu sprawdź stan powłoki przed powtórzeniem polecenia. Wynik może być nieznany.
- Gdy powłoka jest niedostępna, wybierz inną. Przy błędzie backendu sprawdź conpty.dll i x64/OpenConsole.exe z tej samej publikacji. Sondy diagnostyczne AL.Runtime należą do oddzielnego prototypu R01.

## Zbudowanie ze źródeł

Potrzebne są Windows x64, .NET SDK 10, narzędzia Native AOT dla C++ x64 z Windows SDK, Python 3.11+ i dostęp do zależności NuGet. Wskaż lokalny plik Devolutions.Terminal.Control 2027.1.0 lub wyodrębniony z niego lib/net10.0/Devolutions.Terminal.Core.dll. [Skrypt](../../tools/r02/publish.py) sprawdza SHA-256 pakietu i biblioteki. Do kompilacji używa tylko Core.

~~~powershell
$stage = Join-Path $env:TEMP "al-$(New-Guid)"
$package = Join-Path $env:TEMP 'AL-VTAlt0003/devolutions.terminal.control.2027.1.0.nupkg'
rtk proxy python -B tools/r02/publish.py $stage --core $package
if ($LASTEXITCODE -ne 0) { throw 'Błąd publikacji' }
& "$stage/app/AL.Desktop.exe"
~~~

Zmień ścieżkę pakietu, jeśli jest w innym miejscu. W nowym katalogu powstają app oraz manifest app.json. Opcja --tests dodaje osobne katalogi lab i comparison do izolowanych testów. W comparison wyłączono limit CPU. Do zwykłej pracy używaj wyłącznie app.

[Kontrakt sesji](../../docs/evidence/IT-0011/contract.md) · [Zależności](THIRD-PARTY.md)
