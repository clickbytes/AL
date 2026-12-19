# K9 · uruchomienie i wygaszanie właściciela

Koordynator, 18 grudnia 2026 UTC, po zmianach w OwnerLifetime. Testy uruchamiają wyłącznie izolowane instancje z pustą listą sesji. [Kandydat RC06](../build/rc06/lab.json) ma klienta i hosta z tych samych źródeł co publikacja app. Sonda znajduje się tylko w lab.

~~~powershell
rtk proxy python -B tools/r02/launch.py $lab
rtk proxy python -B tools/r02/idle_race.py $lab $newFolder
rtk proxy dotnet run --project tests/Unit/AL.Session.Client.Tests -c Release
~~~

## Przekierowanie wyjścia

[Przerwana pierwsza próba](rc04-expiry/samples.jsonl) liczyła czas do końca strumienia wyjścia. Po czterech wywołaniach przez ponad 5 s każde przerwano wyłącznie własny proces skryptu. Świeży właściciel odziedziczył uchwyty przekierowanych strumieni. Zachowano dane, a [próba czasu wygaśnięcia](rc04-expiry-02/samples.jsonl) używa pliku tymczasowego i mierzy czas do zakończenia procesu sondy.

Osobna kontrola zażądała końca strumienia po wyjściu klienta jeszcze za życia hosta. Zgodność PID i czasu startu potwierdzono operując na uchwycie procesu. [RC04](rc04-launch.log) dał 55,09 ms pracy klienta i 5041,49 ms oczekiwania na EOF. [HostLauncher](../../../../src/AL.Session.Client/HostLauncher.cs) używa teraz zweryfikowanej ścieżki, CreateProcessW z wyłączonym dziedziczeniem i zwalnia uchwyty utworzonego procesu i wątku. [RC05](rc05-launch.log) dał 1,03 ms i [RC06](rc06-launch.log) 1,14 ms po zakończeniu klienta. Potwierdzono późniejsze wygaszenie właściciela.

## Wygaszanie i przyjęcie

Osiem przerw od 4750 do 5300 ms, trzy powtórzenia, 24 ponowne połączenia. Upływ pięciu sekund sprawdzany jest okresowo. Zachowanie i zmiana generacji są poprawne na granicy wygaśnięcia pod warunkiem zgodności PID oraz czasu startu, braku ponownego użycia zakończonych generacji i pustego stanu. [RC04](rc04-expiry-02.log) dał 15 powrotów i 9 zmian właściciela. [RC06](rc06-expiry.log) dał 11 powrotów i 13 zmian. [Próbki](rc06-expiry/samples.jsonl) mają odpowiednio medianę 28,86 i 59,53 ms, maksima 37,79 i 79,35 ms. To czasy programu konsolowego, niezależne od PERF-04.

Recenzent Sol wykrył, że przy odmowie przyjęcia po decyzji o wygaśnięciu EOF może poprzedzać zwolnienie mutexu. Nazwa może też należeć do nowego procesu. [Polityka połączenia](../../../../src/AL.Session.Client/OwnerConnection.cs) dopuszcza teraz jedno ponowienie powitania po błędzie I/O podczas łączenia z zastanym właścicielem. Przed ewentualnym startem ponownie sprawdza jego obecność. Poświadczone wyjście procesu lub brak procesu o PID uzyskanym z potoku nie potwierdzają tożsamości. Każda próba wymaga ponownego uwierzytelnienia. Brak uprawnienia, niezgodny obraz i błąd protokołu kończą weryfikację. Polecenia użytkownika nie wchodzą w pętlę.

[Test polityki](../integration/Session.Client-unit06.log) wymusza EOF w pierwszym powitaniu, oba wyniki ponownego wyboru, anulowanie, odmowę i limit ponowień. [Test na publikacji](../integration/rc06-admission-01.log) potwierdza odmowy. Seria rzeczywistych połączeń nie dowodzi trafienia dokładnie w wewnętrzny moment odmowy. [Test hosta](../integration/SessionHost-unit06.log) osobno potwierdza wybudzenie starego i nowego kontrolera bez ruchu PTY.
