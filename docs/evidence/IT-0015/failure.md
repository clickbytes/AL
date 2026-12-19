# IT-0015 P4 · pełna baza SQLite i odzyskanie migawki

PASS w kompilacjach zarządzanej i Native AOT na Windows x64. Próba używała przypiętych pakietów Microsoft.Data.Sqlite.Core 10.0.8, SQLitePCLRaw.provider.e_sqlite3 3.0.5 i SQLite 3.53.4.

## Metoda

[Test](../../../tests/Unit/AL.Workspaces.Tests/SqliteFailureChecks.cs) utworzył bazę w katalogu tymczasowym. Zapisał migawkę nazwaną, trzy migawki automatyczne tego obszaru roboczego i jedną automatyczną innego obszaru. Callback SQLite ustawiał `PRAGMA max_page_count` na 4 wyłącznie dla uchwytu tej bazy. Ustawienie dotyczy uchwytu, dlatego callback wykonał się przy otwarciu połączenia przez rzeczywisty zapis `SaveAutomatic`. Po próbie callback wyrejestrowano.

Test wywołał zapis poprawnej migawki z trzema oknami, dziesięcioma kartami w każdym i czterema panelami na kartę. SQLite zwrócił kod podstawowy i rozszerzony 13, `SQLITE_FULL`. Nowy rekord nie powstał. Wszystkie wcześniejsze rekordy zostały, a odczyt najnowszej zgodnej migawki zwrócił poprzednią migawkę nazwaną. Po zdjęciu limitu ten sam zapis powiódł się. Baza wzrosła z 4 do 16 stron, a retencja zostawiła dwie najnowsze migawki automatyczne bieżącego obszaru oraz zachowała migawkę nazwaną i rekord innego obszaru.

## Prywatność i plan odzyskania

Test sprawdził dokładny zestaw pól JSON okna, karty, panelu i powiązania z sesją w zapisanym rekordzie. Powiązanie zawierało wyłącznie generację właściciela i identyfikator sesji. Rekord nie zawierał transkrypcji, poleceń, środowiska ani praw pisania.

Plan dla odzyskanej migawki zwrócił `Unknown` przy braku dostępnego właściciela lub pustej generacji, a `Interrupted` przy innej generacji lub braku sesji w bieżącym inwentarzu. Te wyniki nie zawierały celu dołączenia. Zgodna generacja i żywa sesja zachowały odwołanie do dołączenia.

~~~powershell
rtk proxy dotnet restore src/AL.Workspaces --locked-mode
rtk proxy dotnet run -c Release --project tests/Unit/AL.Workspaces.Tests
$out = Join-Path ([IO.Path]::GetTempPath()) ('AL-WorkspaceFailure-AOT-' + [guid]::NewGuid())
rtk proxy dotnet publish -c Release tests/Unit/AL.Workspaces.Tests -r win-x64 -p:PublishAot=true -p:IlcTreatWarningsAsErrors=true -o $out
rtk proxy (Join-Path $out 'AL.Workspaces.Tests.exe')
~~~

Próba nie używała bazy użytkownika ani nie wypełniała fizycznego dysku. Weryfikacja obejmuje magazyn i plan odzyskania. Nie obejmuje awarii procesu GUI, rzeczywistej utraty hosta ani zachowania systemu plików po awarii zasilania.
