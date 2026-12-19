# CG02 — tożsamość w ekstraktorze

2026-12-18 · PARTIAL · [Kod i cztery próbki](../../IT-0002/cg/probe.cjs) · [Dane](../../IT-0002/cg/observations.jsonl)

Wykorzystano próby z CG01 dla C#, Rust, Python i TypeScript. Porównano pole id symbolu wywołującego po pojedynczej zmianie wejścia. Dwa uruchomienia skryptu w nowych procesach zwróciły identyczne dane.

| Zmiana | Niezmienione ID / badane |
|---|---:|
| Ponowna ekstrakcja bez zmian | 4/4 |
| Zmiana argumentu 7 na 8 | 4/4 |
| Pusty wiersz na początku pliku | 0/4 |
| Zmiana nazwy funkcji | 0/4 |
| Przeniesienie do podkatalogu | 0/4 |

Wynik wyjaśnia [generateNodeId w źródle CodeGraph](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/extraction/tree-sitter-helpers.ts#L25). Wejściem skrótu są ścieżka, rodzaj, nazwa i wiersz. Zmiana kodu przy zachowaniu tych pól może zachować ID mimo zmiany działania. Sam numer wiersza wystarcza do utraty zgodności przy niezmienionym działaniu.

**Decyzja lokalna.** W SG przechowywać osobno logiczny identyfikator, rewizję treści oraz lokalizator CodeGraph dla danego snapshotu. Przy braku jednoznacznego mapowania oznaczyć relację do przeglądu. Sprawdzić tę decyzję po przeniesieniu metody w SG11.

Pełny test usunięcia, synchronizacji i przebudowy bazy ma status NOT RUN. W AL brak zatwierdzonego indeksu. Próbki korzystały bezpośrednio z parsera i nie utworzyły bazy.
