# S9 · próba porównawcza odbioru klatki

Koordynator, 19:04 UTC, 18 grudnia 2026. Wstępny [pomiar](perf01-echo-01.json) na perf01, 65/65 poprawnych odczytów, mediana 31,35 ms i p95 56,01 ms do piksela Skia. Najwięcej czasu przed dostępnością klatki w kontrolerze. Hipoteza przed modyfikacją odbioru w kodzie klienta i hosta. Oczekiwanie na zmianę offsetu na drugim kanale bez zajmowania sekcji poleceń zmniejszy medianę o co najmniej 5 ms i obniży p95 względem cyklicznego odczytu co 30 ms. Celem jest p95 do 50 ms.

Porównać q07 z wersją oczekującą na zmianę. Te same okno, obciążenie i ograniczenia CPU. Sekwencja A B B A, po 65 zmian koloru, osobne procesy, minimum 2 s stabilizacji. Porównać medianę oraz p95 najbliższej rangi bez usuwania skrajnych próbek. Wymagać wszystkich zgodnych pikseli, braku zaległych wejść oraz regresji PTY i praw. Przed przyjęciem przejrzeć obciążenie, utratę ramek, wpływ na odłączenie i czas oczekiwania na kontrolę. Pomiary służą wyborowi implementacji przed T10 i P10. Nie są końcową oceną czasu prezentacji. W tle trwa próba jednego licznika bez okna, zapisać zakłócenia.

## Druga hipoteza po A B B A

19:10 UTC. W [B2](../cpu/b2/paint.json) najwolniejsza próbka numer 47 trwała 695 ms przy zapisie 0,25 ms. [Licznik](../cpu/b2/monitor.jsonl) pokazał 7,156 s czasu CPU programu obciążającego bez zmian w sześciu kolejnych odczytach co około 100 ms. To wskazówka do zbadania planowania pracy, bez wnioskowania o przyczynie z jednego zdarzenia. W próbach B każdy klawiszowy zestaw wejściowy dawał zwykle dwie klatki zamiast jednej.

Wariant C przesuwa grupowanie na właściciela. Po sygnale o zmianie dać krótki czas na dopełnienie odczytu przed snapshotem. Nie zajmować blokady. Pierwsze otwarcie nadal bez opóźnienia. Porównać B C C B z tym samym programem, spodziewać się mniejszej liczby klatek i mniejszego czasu CPU GUI przy p95 odczytu poniżej 50 ms. Sprawdzić również B z identycznym pojedynczym obciążeniem bez limitu CPU. Zachować limity pamięci, liczby procesów, zamknięcia grupy i ograniczenie czasu działania programu testowego.
