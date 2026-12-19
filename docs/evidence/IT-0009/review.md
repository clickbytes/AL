# IT-0009 · niezależny przegląd AL

Zakres obejmuje AL.Contracts, AL.Runtime, tests/Unit, porównanie ze źródłami ModuleApps i próby dwóch publikacji win-x64 z IterationB (managed-01, aot-01). Ocena dotyczy wersji przed poprawkami.

## Blokada odbioru anulowania CLI

W obu publikacjach Ctrl+C podczas oczekiwania na stdin pozostawia proces aktywny. Po zamknięciu pustego potoku dostaję kod 2 i invalid_json. Po dosłaniu poprawnego zapytania i EOF dostaję 3 i cancelled. Program.cs przechwytuje sygnał, ale w Input.ReadAsync trwający odczyt nie kończy się po anulowaniu. Przy EOF kod przechodzi prosto do Parse.

Odtworzenie na Windows w osobnej konsoli testowej (Python, DETACHED_PROCESS, AllocConsole). Uruchomiłem measure z pustym otwartym stdin=PIPE, po starcie dziecka wyłączyłem obsługę Ctrl+C w rodzicu przez SetConsoleCtrlHandler(NULL, TRUE). Po 600 ms wysłałem GenerateConsoleCtrlEvent(0,0) wyłącznie w tej konsoli. Po 1000 ms poll() wciąż zwracał None. Zamknąłem stdin bez danych. W osobnej próbie po 800 ms oczekiwania przesłałem {"columns":2,"rows":3} i EOF. Zalecam test wymagający wyjścia 3 przed zamknięciem potoku oraz przerwanie oczekiwania na odczyt z zachowaniem bezpieczeństwa zwalniania strumienia.

## Pozostałe wyniki

Obie publikacje zwracają 2, pusty stdout i invalid_json dla samotnego surogatu w nazwie pola, bajtu FF w nazwie, powtórzenia columns przez \u0063olumns oraz podwójnego BOM. Zerowa szerokość daje invalid_grid. Walidacja wymiarów następuje dopiero w GridModule po uruchomieniu hosta, przed publikacją. Jeżeli wymagamy zera aktywacji dla błędów domenowych, trzeba współdzielić walidator z wejściem CLI.

Przegląd statyczny potwierdza rozdzielenie walidacji grafu, cyklu życia i transportu. ModuleHost sprząta także częściowo uruchomiony moduł, w odwrotnej kolejności, bez przejęcia anulowanego tokenu. LifetimeTests sprawdzają zachowanie obu wyjątków startu i wycofania. LocalClient odróżnia anulowanie oczekującego od aktywnego żądania.

Sygnatury odpowiadają platform/Abstractions/Api.cs. LocalPublisher przekazuje wyjątek obserwatora bezpośrednio, podczas gdy platform/Core/Publisher.cs mapuje zwykłą awarię dostarczenia na delivery_failed. Test zatrzymanego obserwatora wywołuje OnAsync bezpośrednio. Przed IT-0010 warto sprawdzić awarię przez Measurement i uzgodnić kod błędu na granicy transportu.
