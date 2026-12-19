# IT-0007 — awarie i aktualność dowodów

Plan z 2026-12-18 przed eksperymentami. Po [IT-0005](../IT-0005/plan.md) i [pomiarach IPC](../IT-0006/al/results.md) można sprawdzać awarie AL, a po teście adaptera także aktualność SG. Kryteria R00 pozostają bez zmian.

## AL

1. Powtórzyć sesję ze sterowanym klientem i pracującym potomkiem pod oboma limitami. Śmierć klienta powinna zachować procesy, postęp i działające wejście. Zamknięcie działa wyłącznie na kontrolowane drzewo.
2. Osobno ubić własny proces właściciela przy aktywnej pracy. Nadzorca przed awarią trzyma uchwyty oczekiwania na oba konkretne procesy, bez kopii uchwytu job. Zaliczenie wymaga potwierdzenia ich życia przed awarią i wyjścia w 5 s po awarii. Mierzyć czas. Zabezpieczyć nieudaną próbę, rozróżnić sprzątanie awaryjne. Wykonać trzy próby.
3. Dwa testy tożsamości procesu. Zły czas utworzenia i prawidłowy PID muszą być odrzucone przed wykonaniem operacji, aktualna para musi działać. Oddzielnie szukać rzeczywistego ponownego użycia PID wyłącznie w wynikach własnych prób. Bez forsowania rotacji procesów. Brak takiego zdarzenia pozostawia GOV-02 częściowe.
4. Pierwotne GOV-03 pozostaje FAIL. Oddzielić hipotezę o szczycie od reakcji na odmowę. Powtórzenie nie zmienia pierwotnego protokołu.

## SoftwareGraph i CodeGraph

- SG05. Zmiana treści kryterium w kopii, dowodu albo kodu unieważnia aktualność wskazanego wyniku. Sprawdzić kontrolę bez zmian i z brakującym dowodem. Sama sugestia nie może potwierdzić testu.
- CG06. Przed zapytaniami zamrozić mały wzorzec ręczny C# z wywołaniem jednoznacznym, przeciążeniem, identycznymi nazwami w różnych typach oraz przykładem spoza zbioru. Porównać pary wywołujący → cel z wiązaniem semantycznym Roslyn dla tej samej kompilacji, a także z ekstrakcją i jawnie opisaną heurystyką. Mierzyć TP, FP, FN, zakres i koszt osobno. Bez indeksu nie przypisywać heurystyce wartości jakości końcowego grafu CodeGraph.
- Wariant C z wynikami adaptera wymaga rzeczywistego indeksu, tej samej rewizji, izolowanych agentów i powtórzenia A i B. Bez tych warunków NOT RUN.
