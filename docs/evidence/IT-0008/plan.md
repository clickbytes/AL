# IT-0008 — powtórzenie prób i decyzje R00

2026-12-18. Obejmuje wyniki [02](../IT-0002/results.md)–[07](../IT-0007/plan.md). Niezależne próby można wykonywać po otrzymaniu wyników ich poprzedników. Decyzje dopiero po recenzji. Zapis pierwotnych wyników pozostaje bez zmian.

## AL

- Powtórzyć publikacje z katalogu samych źródeł i bez poprzednich artefaktów w katalogu wyjściowym. Wskazać ponownie użyte zależności, dane hosta i brak drugiego komputera. Zachować listę wejść, wersje, końcowe wyniki oraz logi. Zastosować uprzednie kryteria na tych samych wejściach. Zatrzymać obciążenie po niepotwierdzonym sprzątaniu.
- AOT i managed. Uruchomić typowane operacje i negatywne przypadki. Zbadać niezależność od środowiska zgodnie z AOT-01 w dostępnym zakresie. Utrzymać ograniczenie zakresu integracji ModuleApps.
- Powtórzyć PTY-01 i GOV-02, obie awarie, wejście po utracie klienta oraz kontrolowaną odmowę alokacji. Powtórzyć porównanie 5% i 15% z metodą [IT-0005](../IT-0005/plan.md), w osobnym oknie bez innych testów obciążeniowych. Ponowić IPC na rzeczywistym zapisie z PTY, przeliczyć próbki.
- VT. Na obu kandydatach z IT-0003 porównać szerokie znaki, łączenie znaków, fragmentację UTF-8 i ponowne zawijanie przy zmianie liczby kolumn. Przed uruchomieniem zapisać dokładne wejścia i kryteria. Sprawdzić komórki, kursor i zmianę treści przy zwężaniu i poszerzaniu. Wyniki bez renderera oceniają stan terminala. Oddzielić zachowanie biblioteki od narzuconej polityki produktu.
- ADR obejmie wybór silnika do następnej próby, placement, transport, AOT oraz relację job z ConPTY. Zapis obowiązuje w granicach dowodów. Blokada R00 pozostaje przy niezaliczonym kryterium.

## SoftwareGraph

Odtworzyć testy importu, planowania, kontekstu, oceny dowodów i sugestii. Sprawdzić przypadki braku indeksu oraz odmowy podania sugestii dla niepełnych wyników. Zachować oddzielne ograniczenia dla prób na danych kontrolowanych. Ocenić zgodność interfejsu na podstawie kodu CLI i przebiegów. Zestawić CG00–07 i zapisać decyzję o sposobie utrzymania, mechanizm wycofania, koszt i braki. Sprawdzić, czy inna sesja potrafi wznowić właściwy krok z dokumentów. Brak danych nie daje zgody na zamknięcie etapu.
