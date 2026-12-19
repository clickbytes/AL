# IT-0003 — interaktywny ConPTY i wiarygodność zależności

2026-12-18 · AL/01 po [IT-0001](../IT-0001/results.md). SG/CG po [IT-0002](../IT-0002/plan.md).

- AL/01. Zbudować niezależny, ograniczony czasowo prototyp Windows x64 na .NET 10 w spikes/AL.PtyProbe. Prawdziwy PowerShell i kontrolowany test TUI, UTF-8/Unicode, wejście, wyjście, resize, Ctrl+C, exit i sprzątanie. Sprawdzić izolację dwóch sesji. Zarejestrować zakres sygnałów i surowy bezpieczny strumień do odtworzenia. Hipoteza: niezależny odczyt i zapis pozwolą utrzymać responsywność i zakończyć klienta bez zawieszenia. Osobno ocenić licencje i kompatybilność silników VT. Nie deklarować jakości obrazu na podstawie samych bajtów.
- SG/02–03. Sprawdzić odczyt z Git i katalogu bez historii, zachowanie bajtów oraz wybór następnego zadania, blokady, cykl, nieznany cel i zmianę nazwy. Wzorzec ręczny i kopie testowe, oryginały bez zmian.
- CG/02. Określić zakres stabilności ID po zmianie treści, nazwy, ścieżki i po ponownej ekstrakcji. Pracować na małych danych wejściowych. Dla braku zatwierdzonego indeksu test pełnej przebudowy ma status NOT RUN.
- EVAL. Zachować artefakty w katalogach al, sg i cg. Oddzielić wyniki rzeczywiste od ograniczeń środowiska. Powtórzyć test interakcji i co najmniej jeden błąd grafu.
