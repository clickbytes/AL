# IT-0010 · ponowna kontrola b3

Niezależnie uruchomiłem [smoke.py](review/smoke.py) na aot-b3 (SHA-256 EXE `7a71fc7d9a93f8ecf41e4db53b05aeb22744fde28b79c28009644e278473c22a`) i opublikowany testaot-b3 AL.Runtime.Tests.exe. Oba zakończyły się kodem 0. Użyłem istniejących publikacji, bez własnej kompilacji.

Instancja `293774b5-6d6f-46f9-9d94-12ceff7cfae3`. Osiem poprawnych odpowiedzi, różne requestId, PID 19728, generacja `1eabe501-a389-408f-b63d-fa9bd789ffbe`. Odmowy dla błędnej wersji, obcej i niedostępnej generacji zgodne z oczekiwaniem. Po 4 s i ponownym uruchomieniu PID 9156, generacja `6b9340b1-67a8-4b22-a08f-e297d209dc7d`.

## Ocena poprawek

Oba zastrzeżenia z [pierwszego przeglądu](review.md) zamykam w badanym zakresie.

- BrokerClient.Validate dobiera schemat do operacji, sprawdza wynik pomiaru i odrzuca nieznane kody. BrokerChecks potwierdza odmowę dla pustego wyniku, podmiany statusu za pomiar, błędnej wartości, nadmiarowych i powtórzonych pól.
- BrokerServer sprawdza także session.IsIdle. LocalClient zachowuje rezerwację do zakończenia aktywnej pracy. BrokerPressure potwierdza dostępność statusu po przekroczeniu czasu bezczynności, zachowanie generacji i opróżnienie kolejki po odblokowaniu.
- Wynik testu przeciążenia wyniósł `outstanding=8 refused=8 status=ok completed=8`. Limit ośmiu obejmuje aktywne wywołanie, cztery miejsca kolejki i oczekujących na zapis. Status omija tę kolejkę.

## Zakres R01 według START.MD §13

Rekomenduję przyjęcie poprawek b3. Test 16 klientów pyta o status po ośmiu odmowach. Nie sprawdza dostępności przy wszystkich 16 połączeniach zajętych odczytem ramek. Przed pełnym zaliczeniem IPC-01 zmierzyć dostępność komendy kontrolnej w tej sytuacji. Próba odłączenia używa stałego opóźnienia 100 ms bez potwierdzenia przyjęcia żądania. Dodać synchronizację z licznikiem pracy. Ta recenzja nie sprawdza przejść uprawnień IPC-02, zgodności próbek upstream ani zakończenia procesu przy trwale zablokowanym handlerze.
