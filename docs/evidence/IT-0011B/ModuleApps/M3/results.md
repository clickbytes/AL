# M3 · cykl życia

[Kontrakty](../../../../../src/Sessions/AL.Session.Contracts/Control/SessionEvents.cs) obejmują SessionCreated, SessionAttached, SessionDetached, WriterChanged, CpuLimitChanged i SessionEnded. Metryka zdarzenia zawiera generację, ID sesji, sekwencję i epokę. Nie przenosi treści terminala, argumentów, identyfikatora piszącego ani uprawnień.

[SessionEventBuffer](../../../../../src/Apps/AL.SessionHost/Sessions/SessionEventBuffer.cs) utrzymuje spójny widok aktywnych procesów i wspólną pozycję. [SessionEventDispatcher](../../../../../src/Apps/AL.SessionHost/Hosting/SessionEventDispatcher.cs) ma oddzielną kolejkę do 256 zmian na odbiorcę oraz sygnał odbudowy niezależny od miejsca w kolejce. Dzięki temu utrata ostatniego powiadomienia również powoduje odczyt migawki. Odbiorca działa poza sekcją krytyczną zmiany. SessionActivity jest wewnętrznym widokiem diagnostycznym. Nie ma gwarancji dostarczenia każdego zdarzenia ani trwałego dziennika po restarcie.

[SessionEventChecks](../../../../../tests/Unit/Apps/AL.SessionHost.Tests/SessionEventChecks.cs) przeszły w obu konfiguracjach managed. Próby obejmują kolejność i brak nadmiarowych zmian, przepełnienie, awarię odbiorcy, niekooperujące oczekiwanie, kompozycję i zatrzymanie. Przegląd wyścigów doprowadził do poprawek kolejności odebrania zapisu i usunięcia członka, ochrony ID podczas kończenia procesu, warunkowego usuwania konkretnej instancji oraz ograniczenia oczekiwania na odbiorcę. Po błędzie ostatniego powiadomienia odbudowa nie czeka na kolejne zdarzenie.

Test blokady wewnętrznego odbiorcy jest kontrolowany w procesie testowym. Wersja produkcyjna nie udostępnia polecenia do wywoływania blokady z IPC.
