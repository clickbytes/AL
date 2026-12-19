# IT-0010B · Próby kolejki lokalnej

Trzy serie po pięć kolejnych partii, każda seria na świeżym kliencie LocalClient. Test korzysta wyłącznie z poprawnych zapytań CountCells i asynchronicznej bariery handlera w pamięci. Pojemność kanału to dwa oczekujące zapytania. Limit łączny SendWhenReadyAsync to cztery.

W każdej partii bariera zatrzymuje jedno aktywne zapytanie. Dwa zapełniają kolejkę, kolejne czeka na miejsce, ostatnie przekracza limit i ma zwrócić `not_admitted`. Anulowanie piszącego przed przyjęciem zwalnia rezerwację, anulowanie wpisu w kolejce zachowuje jego miejsce do odczytu. Po zwolnieniu bariery test oczekuje zgodnych wyników obu wykonanych zapytań, zera w Outstanding i powodzenia nowego zapytania.

Warunek odbioru to piętnaście partii z wynikiem trzech wykonań, dwóch anulowań i jednej odmowy na partię. Handler zapisuje identyfikatory i kolejność wykonania. Porównanie całej listy z oczekiwaną wykrywa duplikaty, pominięcia i wykonanie anulowanych zapytań. Uruchomienie ma globalny termin 15 s jako zabezpieczenie przed zawieszeniem.

Wyniki odnoszą się do kolejki lokalnej. Dostępność IPC i pomiary transportu pozostają osobnymi punktami odbioru. Historyczne wyniki znajdują się w [raporcie b4](../../IT-0010/results.md).
