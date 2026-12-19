# CG03 — kontrakt zapytań w CodeGraph 1.6.7

2026-12-18 · [Przypięte źródła](../../IT-0001/cg/provenance.md) · [Próba braku indeksu](no-index.jsonl)

**Wybór do prototypu** — klient uruchamia zewnętrzny CLI jako proces i czyta stdout oraz stderr oddzielnie. Przy braku indeksu zwraca jawny stan unavailable i nadal udostępnia plan. Nie wywołuje automatycznie init, sync ani index.

| Wejście | Obserwacja lub kontrakt źródłowy | Konsekwencja |
|---|---|---|
| CLI status --json | W pustym katalogu kod 0 i initialized=false. | Kod wyjścia oznacza udany odczyt stanu. Sprawdzić również wartość pola. |
| CLI query Demo --json --limit 1 | W pustym katalogu kod 1, pusty stdout i komunikat błędu na stderr. Dla aktywnego indeksu źródła przewidują tablicę oraz ostrzeżenia na stderr. | Oddzielić brak indeksu od pustej tablicy. Oznaczyć ucięcie, przebudowę i nieznane ostrzeżenie. |
| SDK CodeGraph.open(path, {readOnly:true}) | Odrzucona obietnica przy braku indeksu. Kod 2 nadał testowy handler. [Implementacja open](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/index.ts#L476). | Wymaga środowiska JS i obsługi wersji natywnej paczki. Pozostaje kandydatem do operacji grupowych. |
| MCP codegraph_search | [handleSearch](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/mcp/tools.ts#L3524) ogranicza limit do 1–100, domyślnie 10. Wynik jest formatowany i może być obcięty. | Użyteczny dla człowieka i sesji agenta. Trwałe relacje wymagają danych strukturalnych. Odczyt statyczny, wykonanie MCP NOT RUN. |

**Metoda** — utworzono pusty katalog tymczasowy. Wywołano CLI przez RTK ze wskazaniem tego katalogu jako ścieżki projektu, a w dołączonym node.exe załadowano SDK z paczki nadrzędnej. Po każdym wywołaniu potwierdzono brak wpisów w katalogu. Log zawiera pojedyncze czasy ścienne z uruchomieniem procesu, bez wniosków o wydajności. Brak indeksu wyklucza sprawdzenie pełnej ścieżki pozytywnej w AL. Dla CG05 przygotować kontrolowane procesy testowe zwracające znane tablice, dane błędne i spóźnione odpowiedzi. Wynik próby z fixture oznaczać osobno.
