# Po [recenzji CLI](review.md)

15:33 UTC. [Pierwsza wersja](run-01/manifest.json) przeszła 47 par prób z zamkniętym wejściem. Sygnał Ctrl+C przy otwartym potoku nie zakończył polecenia. Po odczycie EOF bez danych pojawił się nieprawidłowy błąd JSON. Testem poprawki będzie osobna konsola testowa oraz wejście bez EOF w obu publikacjach. Wymagać wyjścia 3 i cancelled bez konieczności zamykania potoku w ciągu 4 s od sygnału.

Dodatkowo ujednolicić błąd dostarczenia zdarzenia z ModuleApps i potwierdzić zachowanie przy anulowaniu oraz weryfikację wymiarów przed startem modułów. Powtórzyć testy funkcjonalne i obie publikacje. Zapis wcześniejszych wejść sprzed korekty w snapshot.json pozwala potwierdzić dawny zestaw. Zmiana zachowania blokującego odczytu dotyczy wyłącznie jednorazowego procesu CLI.
