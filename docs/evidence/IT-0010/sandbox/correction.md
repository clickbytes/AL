# Pierwsza próba b2

15:51 UTC. [Raport](b2/report.json) ma oba wyjścia usage i kod 2 dla lokalnych przypadków, oba wywołania brokera udane oraz brak współdzielonego .NET. Zmiana tekstu i oczekiwanego wyniku ze starego kontraktu nie wystarczyła. Pierwsza wersja skryptu nie ustawiła argumentu measure dla bezpośrednio uruchamianego procesu. Zachowujemy wynik CASE_MISMATCH. W kolejnej próbie dodać tylko ten argument. Ten sam SHA-256 EXE, warunki i przypadki.
