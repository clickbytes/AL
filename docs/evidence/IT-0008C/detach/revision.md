# Przegląd pilota przed serią 30-minutową

15:06 UTC, przed pilot-02. Po [recenzji](../review/before-long.md) dodano zapis pary licznik i offset pod tą samą blokadą przy odnotowaniu zakończenia klienta oraz po zaobserwowaniu nowego postępu. Oddzielono nieudane pobranie ustawień od wywołania jawnego stop. Błąd diagnostyki blokuje zaliczenie. Zachowano [wcześniejsze źródła](pilot-01/sources.json) i nie zmieniono progów. Spodziewamy się 3/3 wizyt z postępem udokumentowanym dwiema granicami, jednej wykrytej luki oraz 6/6 migawek przy każdym podziale strumienia. Po odtworzeniu tych wyników test 1800 s w tej samej wersji.

Wizyty mierzymy od startu harmonogramu, po kontroli nieprawidłowych żądań. 1800 s oznacza czas od pierwszej do ostatniej wizyty. Najdłuższa przerwa między planowanymi startami klientów to 110 s.
