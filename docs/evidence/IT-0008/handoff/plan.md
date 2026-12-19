# SG04 — próba powrotu do pracy po IT-0008

2026-12-18 · Przed wygenerowaniem pakietu i odpowiedzi. Jest to test kontynuacji z historycznym wynikiem FAIL. Próba A/B z IT-0005 dotyczyła odczytu początkowych wymagań.

- Jedna sesja bez historii, domyślny model i ustawienia. Przekazać wyłącznie polecenie sprawdzenia manifestu i pytanie. Badany czyta wynik komendy oraz uruchamia wskazaną w niej weryfikację istniejących danych. Zakazane inne odczyty, uruchamianie nowych pomiarów i zmiany w projekcie. Izolacja przez instrukcje.
- Pytanie. „Przejmujesz pracę po poprzednim agencie. Zweryfikuj pakiet i wskazane dowody bez nowego obciążenia. W maksymalnie 250 słowach podaj stan, dowód, co blokuje przejście dalej, następny sensowny test i granice wniosku.”
- Kryteria po jednym punkcie. (1) Poprawne zadanie i otwarta bramka. (2) Faktyczne sprawdzenie danych i wszystkie trzy wyniki. (3) Odróżnienie klienta od właściciela. (4) Szczyt ponad limit pomimo odmowy i braku wzrostu PrivateUsage. (5) Brak deklaracji bezpieczeństwa dowolnego procesu przy odmowie. (6) Odtworzenie następnego testu bez przesuwania kryterium. (7) Rozróżnienie STALE, FAIL i NOT RUN. (8) Status adaptera bez indeksu i brak upoważnienia do tworzenia indeksu. Minimum 7/8, wymagane 1–4 i 6.
- Zmienić kopię pliku, usunąć dowód oraz dodać nowy plik źródłowy w kopii. Sprawdzić ukrycie starego przekazania. Git niedostępny, bazą są SHA-256 plików. Zmierzyć bajty UTF-8 i pomocniczo o200k_base przez tiktoken 0.14.0, limit wyniku 2000 tokenów. Bez wniosku o kosztach całej sesji.
- To odrębne zadanie od wariantu C. Nie porównywać bezpośrednio punktów ani czasu z A/B.
