# IT-0011 · T9 · przejęcie wejścia

Scenariusz `ownership` uruchamia trzy trwałe połączenia z tym samym właścicielem IPC i zakłada w nim jedną kontrolowaną sesję CMD. Używa świeżej instancji testowej oraz oddzielnych kanałów sterowania i danych udostępnionych przez `SessionClient`.

1. Obserwator odczytuje bieżącą epokę i otrzymuje odmowę zapisu, zmiany rozmiaru oraz zamknięcia. Po odłączeniu kontrolującego klienta jego odczyt i zapis są odrzucane do czasu ponownego dołączenia.
2. W ośmiu rundach dwoje dołączonych obserwatorów startuje z tej samej bramki i epoki. Test wymaga jednego przyznania prawa i jednej odmowy `stale_epoch`, wzrostu epoki o jeden oraz zachowania tożsamości procesu CMD.
3. Przegrany i poprzedni kontrolujący wysyłają zapis, zmianę rozmiaru i zamknięcie ze starą epoką. Każda próba ma zakończyć się odmową `stale_epoch`. Zwycięzca dodaje 1 do licznika CMD. Każdy odrzucony zapis dodawałby 100. Odczyt obserwatora sprawdza dokładną wartość licznika i zachowanie pierwotnego rozmiaru siatki.
4. Ostatni zwycięzca zmienia rozmiar i jawnie zamyka sesję. Test czeka na sygnał zakończenia wcześniej otwartego uchwytu procesu powłoki i sprawdza usunięcie sesji z listy.

Scenariusz działa w jednym procesie próbnym, z trzema niezależnymi tożsamościami IPC. Wynik mówi o przejęciu prawa między klientami. Próba nie mierzy harmonogramu wątków ani kolejności dotarcia komunikatów do systemu operacyjnego.

## Wynik

Przebieg Release na Windows x64 zakończył się kodem 0. Uruchomiono oddzielny `AL.SessionHost.exe` i polecenie `AL.SessionProbe.exe ownership` z tego samego katalogu instalacyjnego, przy wspólnym, świeżym `AL_SESSION_INSTANCE`. Po zamknięciu sesji i rozłączeniu wszystkich klientów właściciel zakończył się sam z kodem 0.

```json
{"clients":3,"races":8,"winners":8,"staleTakeDenials":8,"staleMutationDenials":48,"observerMutationDenials":3,"detachedDenials":2,"counter":8,"authorizedResize":1,"confirmedChildExit":1}
```
