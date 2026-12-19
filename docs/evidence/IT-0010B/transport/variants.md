# T3 · dobór limitu na wejściu

Porównanie mechanizmów przy założeniach z [planu modelu](model-plan.md). Czas liczymy od przyjęcia połączenia. Poniższe kontrprzykłady to konsekwencje reguł, bez pomiarów sprzętowych. Warunkiem obsługi jest także prawidłowy nadawca, zgodność operacji z kanałem, wystarczająca ilość czasu na resztę ramki i dostępność budżetu dyspozytora.

| Reguła | Poprawny pierwszy nagłówek po 750 ms | Cztery równoległe krótkie wywołania z jednego procesu | Cztery różne procesy |
|---|---|---|---|
| 500 ms na pierwszy nagłówek | Termin upłynął o 250 ms wcześniej | W granicach limitu, pod warunkiem szybkich nagłówków | Ten sam warunek |
| Limit 2 na proces | Przechodzi przy wolnym miejscu | Dwa ostatnie tracą dostęp przy zajętych dwóch miejscach | Dopuszcza po jednym na proces |
| Wybrane w b6, osobne kanały 16 i 4 oraz wspólny dla obsługi jednego połączenia termin 4 s | Pozostaje około 3250 ms | Wszystkie cztery mogą wejść do wolnego kanału | Wszystkie cztery mogą wejść do wolnego kanału |

Pozostawiamy parametry b4. Zmiana dotyczy rozpoznania znacznika właściciela i wydzielenia budżetu zadań do wspólnego testowania. Termin 4 s obejmuje też obsługę i zapis odpowiedzi. Samo dotrzymanie czasu nagłówka nie jest obietnicą wykonania. Nie ma gwarancji dostępności po zajęciu również kanału statusu. Stan zajęcia przy przypiętej generacji zwraca `owner_busy` po weryfikacji znacznika. Nadmiar już rozpoznanej pracy pomiarowej ma odrębne `not_admitted`.

Oddzielny limit na proces mógłby pomóc wielu nadawcom, ale w tej próbie legalny proces obsługuje więcej niż dwa żądania. Dalsza decyzja o sprawiedliwości przydziału wymaga pomiaru ich rozkładu i jawnego ustalenia minimalnej współbieżności dla pojedynczej aplikacji.
