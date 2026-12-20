# M2 · zasoby i uprawnienia

[Kontrakty](../../../../../src/Sessions/AL.Session.Contracts/Control/ResourceOperations.cs) obejmują `resources`, `resources.cpu`, `domains` oraz `domains.limit`. Właściciel procesu sprawdza aktualny stan, klienta i epokę wewnątrz sekcji wykonania. Załączony obserwator może czytać dane terminala. Zmiana CPU wymaga aktywnego prawa zapisu. Globalnego budżetu CPU nie dodano. Domena ogranicza liczbę miejsc przydziału.

[ResourceControlChecks](../../../../../tests/Unit/Apps/AL.SessionHost.Tests/ResourceControlChecks.cs) i [ResourceRoutingChecks](../../../../../tests/Unit/Apps/AL.Desktop.Tests/ResourceRoutingChecks.cs) przeszły w Debug i Release. Pokrywają utratę prawa w kolejce, odłączenie i obserwację, przedział od 1 do 500 punktów bazowych, węższy pułap, błędy zasobów i zmianę właściciela. Żądania odrzucone przed zapisem nie wywołują zmiany Job. Obniżenie CPU nie oddaje rezerwacji. Próba dwóch okien z paczki B przeszła. Nie stanowi ona ręcznego odbioru każdego widoku ustawień.

[CpuBudgetChange](../../../../../src/Apps/AL.Desktop/Resources/Budgets/CpuBudgetChange.cs) pamięta proces, jego czas startu, PID hosta, odczyt i lokalną rewizję. Zmiana budżetu sprawdza skład grupy i uprawnienia przed zapisem. Niepotwierdzony wynik przerywa kolejne zapisy. Wycofanie sprawdza stan przed przywróceniem poprzedniej wartości.

Protokół v1 nie zapewnia atomowej transakcji wielu terminali ani porównania rewizji Job po stronie systemu. W razie niepewności należy ponownie odczytać bieżące wartości. Nie wolno automatycznie powtarzać częściowo wykonanej komendy.
