# Paleta poleceń Avalonia

Sesja zawiera ekrany. Ekran zawiera panele. Okno pokazuje ekrany, a panel pokazuje terminal lub miejsce do przywrócenia. Paleta używa tych samych nazw co Explorer i zakładki. Wyświetla ikonę działania, kategorię, cel i dostępny skrót.

Wyszukiwanie uwzględnia nazwę polecenia, aliasy, kategorię i cel. Zmiana nazwy korzysta z istniejących ścieżek Explorera. Polecenia skierowane do widoku zapisują jego identyfikator i sprawdzają, czy cel nadal istnieje. Zakończenie terminala zachowuje potwierdzenie i wymaga aktualnego prawa do pisania.

Usuwanie zapisanego układu otwiera Layouts, gdzie można wybrać nazwaną migawkę i potwierdzić jej usunięcie. Usuwanie zapisanej sesji otwiera Sessions. Po potwierdzeniu bazy danych rekord sesji i jego historia znikają w jednej transakcji. Okna tej sesji trzeba najpierw zamknąć. Terminale hosta oraz osobne preferencje i archiwa pozostają dostępne według własnych zasad.

## Sprawdzenie

- Wyszukaj `rename session`, `rename pane` i nazwę obiektu. Sprawdź kategorię oraz cel.
- Przełącz ekran albo zamknij panel, gdy paleta wskazuje wcześniejszy obiekt. Akcja na znikniętym obiekcie ma się zatrzymać.
- Porównaj zmianę nazwy z Explorera i palety. Sprawdź panel o tej samej nazwie na innym ekranie.
- Porównaj odłączenie z zakończeniem terminala. Potwierdź zachowanie PID po odłączeniu oraz odmowę zakończenia bez aktualnego prawa zapisu.
- Usuń nazwaną migawkę i zapisaną sesję w odseparowanym profilu. Sprawdź, czy operacja zostawia obcą sesję i jej historię.
- Sprawdź nawigację klawiaturą przy skalowaniu 100–200% i pełną regresję Windows Native AOT.
