# Czy po odmowie pozostaje dostępny commit?

2026-12-18 · Rozszerzenie diagnostyczne po [serii na jednym drzewie](../combined/results.md). Przed implementacją. Szacujemy lukę między odmową 8 MiB a faktycznie dostępną częścią limitu na podstawie zachowania pamięci procesu.

Założenie. Po odmowie 8 MiB i zarejestrowaniu szczytu przekraczającego ustawienie 384 MiB nowe żądanie 2 MiB ma szansę się powieść. Powtórne żądanie 8 MiB powinno pozostać odrzucone. Jeżeli tak się stanie, szczyt nie powinien służyć jako bieżący stan zajętości. Wynik nie dowodzi sposobu wewnętrznego księgowania odmów przez jądro.

1. Próba w osobnym projekcie wiążącym źródła AL.PtyProbe. Tryb memory-detail, bez zmian ustawień. Osobne grupy pod 5% CPU, ten sam PowerShell i kontrolowany potomek, limit 384 MiB. Pomocnicza próba tylko po pierwszym 1455 i maksymalnie 50 udanych alokacjach. Sprawdzić zapas pamięci. Łącznie najwyżej 416 MiB prób i 30 s pracy potomka.
2. Trzy pary mały/zwykły, zwykły/mały, mały/zwykły. Przed zwolnieniem któregokolwiek wcześniejszego bloku wywołać raz VirtualAlloc dla wybranego rozmiaru. Przy sukcesie dotknąć wszystkich stron. Odczytać PrivateUsage potomka przed próbą, po niej oraz po zwolnieniu samego nowego bloku. Utrzymać wspólny nadzór grupy i zachować surowy strumień.
3. Potwierdzenie hipotezy wymaga 3/3 sukcesów 2 MiB ze wzrostem PrivateUsage o 1,5–2,5 MiB i spadkiem po zwolnieniu o 1,5–2,5 MiB oraz 3/3 odmów 8 MiB z kodem 1455 i zmianą poniżej 0,5 MiB. Wymagać kontroli tożsamości, kodów wyjścia 79 i pustych grup. Niepewność sprzątania przerywa serię.
4. Sprawdzić, czy porównywane procesy przed próbą przyjęły tę samą liczbę porcji oraz czy suma PrivateUsage po odmowie mieści się między 2 i 8 MiB poniżej limitu. Niespełnienie warunków porównania raportować oddzielnie. Ocena pamięci z IT-0005 pozostaje bez zmian.
