# CG04 — eksport i przerwanie aktualizacji

**PARTIAL** · 2026-12-18 · CodeGraph 1.6.7. [Pochodzenie pakietu](../../IT-0001/results.md). Nie tworzono indeksu.

W [SDK](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/index.ts) można składać pełny odczyt przez getFiles (3064), getNodesInFiles (2725) i getOutgoingEdgesFrom (2494). Osobno sprawdzić węzły bez źródła i rozwiązania między plikami. getIndexRevision (2250) zawiera czas i liczbę plików. To za mało, by dowieść tożsamości drzewa. getFilesIndexedSince (2258) nie daje kompletnej listy skasowanych plików. W przejrzanym CLI nie znaleziono odpowiednika pełnego eksportu z dziennikiem zmian.

[SyncResult](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/extraction/index.ts#L4350-L4355) zwraca opcjonalne changedFilePaths, addedFilePaths, failedFilePaths i removedFilePaths. Sync jest operacją zapisu. Adapter odczytowy nie powinien sam jej wykonywać. Pominięcie raportu po awarii wymaga porównania pełnego manifestu. Po zmianie celu mogą się też zmienić krawędzie w nieedytowanych plikach.

## Próba konsumenta

`rtk proxy node docs/evidence/IT-0005/cg/checkpoint.cjs <katalog-pakietu-win32-x64>`. [Kod](checkpoint.cjs), [próbki](checkpoint.json). Rzeczywista ekstrakcja źródeł w pamięci, modelowa wymiana migawki. Z 64 małych plików C# przesunięto jeden symbol o linię, przeniesiono plik i zastąpiono inny nowym. Po wyjątku w połowie przebiegu nie zmienił się skrót opublikowanej migawki. W 10 naprzemiennych porównaniach otrzymano taki sam stan 19 350 B bez starych ścieżek. Mediana czasu pełnego odczytu 3680 µs (64 ekstrakcje), przyrostowego 240,5 µs (3 ekstrakcje i pełny przegląd skrótów). Mediana CPU wyniosła 0 µs przy obu metodach. Rozdzielczość jest niewystarczająca.

Wynik nie obejmuje indeksu, relacyjnego eksportu, resolvera, trwałości po utracie procesu ani współbieżnego zapisu. W przyszłym teście adapter odrzuca niekompletną generację, porównuje z manifestem plików i potwierdza pełny graf po zmianie zależności. Przy niepewności pozostawia ostatni spójny wynik oznaczony jako nieaktualny.
