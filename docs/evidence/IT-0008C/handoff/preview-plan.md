# SG04-C02 · przegląd zmian przed publikacją

14:55 UTC. Poprzedni krok zwiększył zakres z 51 do 121 plików. Ręczne odczytanie dwóch list skrótów utrudnia zauważenie pominiętych dowodów. Sprawdzić, czy da się przeglądać wyłącznie różnice i zablokować zapis innego kandydata pod tą samą nazwą.

- `preview ROOT STORE MANIFEST EXPECTED` ma działać bez zapisu, porównać kandydata z wersją EXPECTED wskazaną przez bieżący wskaźnik i zwrócić skrót jego bajtów. Wskazać zmiany zadania, iteracji i reguł wyboru oraz pliki dodane, usunięte z zakresu, zmienione i liczbę niezmienionych. Nie ujawniać treści notatek. Dla usunięcia z zakresu nie sugerować fizycznego usunięcia pliku.
- Przy starej wersji lub zmianie wejść zachować semantykę konfliktu i ukrycia instrukcji. Publikacja po przeglądzie może dodatkowo wymagać skrótu kandydata. Sprawdzać go na tych samych bajtach, które będą archiwizowane. Zachować zgodność dotychczasowego CLI.
- Weryfikacja na dwóch zadaniach kontrolnych, manifestach 1 i 2, konflikcie, zmienionym kandydacie i uszkodzonej historii. Żadnego zapisu w czasie podglądu. Porównać liczbę bajtów opisu różnic z dwiema pełnymi listami przy zmianie pojedynczego wejścia i na rzeczywistym końcowym przekazaniu. Spodziewamy się mniejszego wyniku dla pojedynczej zmiany. Przy globalnej zmianie zakresu podać koszt bez progu.
