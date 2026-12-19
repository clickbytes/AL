# IT-0008B · odrębne wyniki AL i narzędzi

18 grudnia 2026. [Plan](plan.md), [przebieg całej sesji](checkpoints.md). Po tej części AL/R00 pozostawał otwarty. Późniejszą decyzję i jej ograniczenia opisuje [IT-0008C](../IT-0008C/gate.md).

| Pytanie | Co wykazało powtórzenie | Co z tego wynika |
|---|---|---|
| Czy przy odmowie commit rośnie o 8 MiB? | [Trzy pary](memory/results.md) pokazały wzrost szczytu o 8 MiB także po wcześniejszej rezerwacji adresów. Brak takich dodatkowych stron po odmowie. | Stare kryterium FAIL. Przed nową oceną trzeba skalibrować odczyt łącznego bieżącego obciążenia i obserwować potomka oraz rodzica. |
| Czy AOT-01 działa bez współdzielonego .NET? | [Sandbox](aot/results.md). Pierwsza próba ujawniła BOM w PowerShell 5.1. Po jawnym kodowaniu UTF-8 bez preambuły poprawne wyjścia w dwóch sesjach. | Zachować procedurę odtwarzania i błąd początkowy. Dotyczy EXE IT-0002. |
| Czy stare PID da się odrzucić? | [Sam test komponentu](pid/results.md) nie napotkał powtórki. [Żywe uchwyty](pid/live.md) wykazały cztery powtórzenia w 54 procesach, stare referencje odrzucone. | Zachować kontrolę czasu utworzenia i uchwyt podczas operacji. |
| Czy zablokowany odbiorca blokuje resize? | [IPC z ConPTY](ipc/results.md). Po korekcie wyścigu obserwacji rozmiaru dwie pełne serie, 108 sesji i 3456 potwierdzeń. | Rozdzielić sterowanie i dane. Zachować osobną ocenę CPU i opóźnienia. |
| Czy agenci nadpiszą wzajemnie przekazanie? | [SG04-B](sg/results.md) sprawdza poprzednika i niezmienność publikacji. | Sprawdzić działanie z większą liczbą katalogów oraz odtworzenie bez rozmowy. |
| Jakie wyniki daje CodeGraph? | [CG05–06](cg/results.md) zawiera wzorzec przed próbą i powtarzalne NO_INDEX. | Brak punktacji grafu. Nowy indeks wymaga decyzji użytkownika. |
