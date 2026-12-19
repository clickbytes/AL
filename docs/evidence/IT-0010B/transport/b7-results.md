# IPC-01 · b7

[Metoda i przewidywania](exchange-plan.md) · [Odtworzone liczby](replay-b7.json) · [Skrypt](../../../../tools/r01/verify_recovery.py). Odtworzenie wszystkich sześciu przebiegów z katalogu AL wymaga `rtk proxy python -B tools/r01/verify_recovery.py docs/evidence/IT-0010B/transport b7`.

## Wymiana z zegarem systemowym i strumieniem pamięciowym

Po zmianie względem [b6](b6-results.md) test obejmuje ten sam produkcyjny termin, odczyt, rozpoznanie operacji, wywołanie sesji i zapis odpowiedzi. Każda kompilacja ma trzy generacje, pięć cykli po dwie oddzielne konfiguracje. W każdej generacji sesja, moduły i budżety są używane ponownie.

| Próba | Anulowane odczyty | Statusy podczas pracy samych pomiarów | Liczba obserwacji zajętego kanału przy 16 + 4 | Powroty | Min / mediana / maks. ms |
|---|---:|---:|---:|---:|---:|
| [Managed](buffered-recovery-managed-b7.log) | 540 | 240 | 240 | 30 | 4043 / 4075,5 / 4127 |
| [AOT](buffered-recovery-aot-b7.log) | 540 | 240 | 240 | 30 | 4062 / 4100 / 4154 |

Po każdej fali pomiar kontrolny miał właściwy efekt i status przeszedł w tej samej generacji. Każdy oczekujący odczyt zakończył się przez anulowanie, po co najmniej 3900 ms. Maksymalny zmierzony czas powrotu obejmuje też próbkowanie co około 250 ms, obsługę i sprawdzenie dwóch prawidłowych odpowiedzi. Zajętość w tym teście oznacza obserwację braku miejsca w ConnectionBudget.

## Dyspozytor i transport

| Warstwa | Tryb | Pomiary | Odmowy | Statusy | Najdłuższe opróżnienie z kontrolą |
|---|---|---:|---:|---:|---:|
| Sesja | [Managed](flow-managed-b7.log) | 135 | 120 | 75 | 11 ms |
| Sesja | [AOT](flow-aot-b7.log) | 135 | 120 | 75 | poniżej 1 ms |
| Potoki Windows | [Managed](flow-transport-managed-b7.log) | 45 | 0 | 75 | 27 ms |
| Potoki Windows | [AOT](flow-transport-aot-b7.log) | 45 | 0 | 75 | 10 ms |

Pierwsze dwa wiersze mają rzeczywisty dyspozytor, 16 poprawnych zleceń pomiaru na falę, jeden kontrolny po jej zakończeniu i status podczas zajętości. Drugie dwa przechodzą rzeczywistym połączeniem, każda fala ma dwa oczekiwane pomiary i jeden kontrolny. Każdy wiersz obejmuje 15 fal.

W istniejącej regresji Windows po zajęciu miejsc na pomiary status pozostał dostępny. Zablokowany handler nadal zajmował miejsce po upływie budżetu klienta. Przy 16 + 4 odmowa to owner_busy i po zamknięciu 20 połączeń działają oba adresy w tej samej generacji. Do zamknięcia zmierzono [4071 ms managed](../build/b7-unit.log) i [4063 ms AOT](../build/testaot-b7.log). Ta próba jest pojedyncza na kompilację. Nadal nie ma rozkładu czasów powrotu po wielu falach niedokończonych odczytów na rzeczywistym transporcie Windows. Nie zakładamy gwarancji dostępności przy zajęciu również adresu kontrolnego.
