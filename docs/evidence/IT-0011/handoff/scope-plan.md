# SG04 · kontrola zależności po lokalnym zapisie

Po ocenie świeżego czytelnika i zapisie szóstej wersji sprawdzić reakcje nowo zbudowanego czytnika na kopii wyłącznie zadeklarowanych wejść. Polecenie handoff w każdym przypadku musi zwracać tę samą wersję. Dla CURRENT wymagać kodu 0, notatki zgodnej z plikiem i pustej listy różnic. Przy zmianie lub braku pliku wymagać kodu 3, ukrytej notatki i wskazania dokładnie jednego pliku. Zawsze przywracać stan na kopii przed następną próbą.

- Zmiana pojedynczego pliku z surowymi klatkami najbardziej opóźnionego przebiegu, nagłówka świadka, źródła kontrolera i skryptu agregacji. Za każdym razem STALE.
- Brak ładowanego pliku z czasami P10 albo próbek długiego odłączenia RC06. MISSING w obu przypadkach.
- Nowy nagłówek C++ testu w podkatalogu i nowy skrypt pod tools/r02. STALE w obu przypadkach.
- Jako próba granicy utworzyć pusty plik synchronizacji .ready i zmienić plik w artifacts na kopii bez oryginalnej dostawy. Przewidywane CURRENT. Osobna kontrola verify.py --app powinna odrzucić niepełną paczkę. Nie dotykać działającej paczki. To rozróżnia kontrolę źródeł od kontroli dostawy.
