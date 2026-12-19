# Kontrola przenośności przekazania

16:07 UTC. W tymczasowym katalogu odtworzyć 287 wejść, opublikowany rekord i wskaźnik wersji. Oczekujemy CURRENT z notatką bez źródłowego drzewa git i bez indeksu. Kopia ma zawierać tylko pliki z listy dla tej wersji, dlatego testujemy bieżącą notatkę, nie wszystkie historyczne.

Na kopii sprawdzić modyfikację handlera, usunięcie nagrania i dodanie klasy w katalogu obserwowanym. Oczekiwane kolejno STALE, MISSING i STALE. Każda odpowiedź ma ukrywać notatkę i wskazać właściwą ścieżkę. Po przywróceniu plików CURRENT. Dodatkowo pokazać zachowanie nowego katalogu poza zakresem. Spodziewamy się CURRENT pomimo dodanego źródła, gdyż wybór nie jest rekurencyjny. To luka pokrycia, którą trzeba uwzględniać podczas podziału projektu na moduły. Nie zmieniamy oryginału.
