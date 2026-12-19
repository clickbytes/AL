# IT-0010 · rezerwacje SG · wynik wykonawcy

Lokalna próba przeszła. [Plan](plan.md), [zapis wykonania](verification.log), [CLI i odtworzenie](../../../../tools/SoftwareGraph/Reservations/README.md), [test](../../../../tools/SoftwareGraph/verify_reservations.py). Windows, .NET SDK 10.0.403 Release. Dotychczasowa kontrola poprzednika w handoff pozostaje bez zmian. Nowa funkcja obejmuje wyłącznie rejestr zadań.

| Sprawdzenie | Wynik |
|---|---|
| Pierwsza rezerwacja AL/task/R00-transport | 3 rundy po 8 procesów, w każdej jeden zwycięzca i 7 odmów VERSION. Osobne zadanie AL/task/R00-session dostępne w każdej rundzie. |
| Granica czasu | Zapis oczekujący na blokadę do upływu terminu i ponowna próba przed przejęciem odrzucone jako EXPIRED. Próba przejęcia przed terminem odrzucona. |
| Przejęcie i wynik | 1/8 procesów otrzymał wersję 2. Stara wersja oraz niewłaściwy właściciel odrzucone. Przy ośmiu różnych plikach i tej samej poprawnej parze dokładnie jeden wynik, SHA-256 zgodny z plikiem zwycięzcy. |
| Ponowne użycie nazwy | Osobny test tej samej nazwy w wersjach 1 i 2. Odmowa dla 1 przy aktywnej 2. Po zakończeniu wersji 2 i upływie terminu brak następnego przydziału. |
| Błędy | Odrzucono m.in. niepoprawne rekordy, zakres czasu, ścieżki spoza katalogu, wielokrotne dowiązania twarde oraz junction magazynu. Przy indywidualnych odmowach bajty JSON pozostały bez zmian. |

Pierwsze 5 testów przeszło. Po samoprzeglądzie wydzielono parsowanie liczb do CLI, wyłączono dowody wskazujące do rejestru i dodano próbę ponownego użycia nazwy. Ponowne wykonanie 6/6. Zmiana układu plików dotyczy ReservationStore i testów plikowych. Warunki przejęcia i publikacji są w ReservationService. Walidacja rekordu oraz wyznaczenie statusu należą do Reservation. To przegląd wykonawcy, niezależną ocenę prowadzić osobno.

**Decyzja.** Zachować jako próbę na kontrolowanych danych. Wyścig potwierdza liczbę rozstrzygnięć przy wspólnej blokadzie. Sprawdzono żywotność wszystkich procesów przed jej zwolnieniem, bez instrumentowania miejsca oczekiwania każdego klienta. Termin dotyczy decyzji w sekcji krytycznej. Nie badano cofnięcia zegara, awarii dysku, podmiany katalogu w trakcie pracy ani wrogich klientów. Skrót dokumentuje bajty przekazanego pliku i nie nadaje VERIFIED. Bez integracji z planowaniem zależności, ochroną wspólnych plików, CodeGraph, ENTAGLE i historią przekazań.

Następny test po przeglądzie powinien sprawdzić, czy koordynator odmówi drugiej rezerwacji dla różnych zadań ze wspólnym zakresem zapisu. Obecna wersja rozróżnia jedynie identyfikatory.
