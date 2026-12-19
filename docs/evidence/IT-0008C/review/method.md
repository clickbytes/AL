# GOV-03 v2 — niezależna ocena metody

2026-12-18, 14:34 UTC. Odczyt przed udostępnieniem planu v2. Bez nowych obciążeń. [START.MD §13](../../../../START.MD#13-roadmap-krok-po-kroku) (wiersze 1011, 1015, 1171) wymaga pomiaru właściwej metryki OS i kontrolowanej reakcji. Wiersz 621 wskazuje commit grupy na Windows. [Kontrakt Windows](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information) przewiduje odmowę żądania, którego przyjęcie przekroczyłoby limit sumy commit procesów w job.

[events-01](../job-events/results.md) wiąże 6/6 odmów z właściwym job i PID. Przy zmniejszeniu limitu o 64 MiB potomek otrzymał o osiem bloków mniej. W obu kontrolach brak odmów. VirtualQuery obejmuje badany zakres potomka, a suma PrivateUsage jest pomocnicza. Pakiet 10 nie zawiera numeru żądania. Dane silnie wspierają przypisanie odmowy. Historyczny szczyt grupy przekroczył limit przy wszystkich sześciu odmowach. Wynik pierwotnej próby pozostaje **FAIL**.

## Kryteria proponowane przed serią

1. Odczytać limit L, flagę limitu grupy i członkostwo obu procesów przed pracą i po niej. Wskazać podstawę interpretacji bieżącego licznika OS grupy U w bajtach. Sprawdzić reakcję U na udany krok i zwolnienie. Brak lub nieustalona semantyka licznika daje wynik nierozstrzygnięty dla tej metryki.
2. Przy zatrzymaniu na każdej granicy żądania wymagać U ≤ L, bez tolerancji na przekroczenie. Przed odmową bloku B wymagać U ≤ L < U+B. Po odmowie cały blok pozostaje zarezerwowany, liczba przyznanych stron badanego zakresu bez zmian. Zachować zapas commit hosta, porównać dwa limity i kontrole, przypisać pakiet 10 do właściwego klucza, PID i okna. Brak pakietu pozostawia przypisanie niepewne. Sam kod 1455 nie wystarcza.
3. Potwierdzić zwolnienie, reakcję na wejście i zakończenie obu procesów z pustym job. Oddzielnie raportować surowy PeakJobMemoryUsed. Zachować nieudane próby. Opcjonalnie przenieść część przydziałów do drugiego procesu przy stałym L i sprawdzić, czy zmniejszy się budżet pierwszego.

Wniosek dodatni dotyczyłby odmowy nadmiarowego commit w badanych sesjach i stanów obserwowanych na granicach operacji. Próbki nie rozstrzygają przebiegu wewnątrz wywołania. Osobna próba limitu nie domyka bramki tej samej sesji SESS-01.

## Recenzja [planu group-01](../group-commit/plan.md) przed pomiarami

2026-12-18, 14:36 UTC. SHA-256 ocenionej wersji E4FC86DB49292E4D99A72EED7EA4402E214A38838A2EB3358BBAF6DEDD695FE7.

**Metoda odpowiednia do próby na tym hoście.** Zmiana zobowiązania rodzica przy stałym limicie grupy uzupełnia poprzednią zmianę limitu. Prognozę 4 ± 1 bloku sprawdzać w każdej parze. [Microsoft hcsshim](https://raw.githubusercontent.com/microsoft/hcsshim/main/internal/winapi/jobobject.go) w wierszach 54 i 131–138 potwierdza klasę 28 i dwa pola uint64. Jednostki i przydatność pierwszego pola wymagają lokalnej kalibracji. Drugi odczyt przez P pomaga wykryć niespójność, ale oba liczniki mogą korzystać z tych samych danych jądra.

Zalecenia przekazane przed serią.

- Doprecyzować wymóg kompletności U dla wszystkich ośmiu sesji, rozmiar 16 B i kalibrację w obu kontrolach (sukces i zwolnienie). Niedostępny lub nieskalibrowany U pozostawia ocenę tej metryki nierozstrzygniętą.
- Zmierzyć też zmianę U przy przygotowaniu samego rodzica, z progami jak dla jego PrivateUsage. To sprawdzi współudział obu członków w U. Raportować różnicę U − P na granicach.
- Jeśli suma stanu sprzed sukcesu i żądania przekroczy L, zachować FAIL konserwatywnej prognozy. Przy stanie po sukcesie ≤ L taki wynik sam w sobie nie dowodzi przyjęcia przekroczenia, bo między odczytami mogło nastąpić zwolnienie.

Ocena dotyczy metody. Nie jest zgodą na termin obciążenia ani klasyfikacją przyszłych danych.
