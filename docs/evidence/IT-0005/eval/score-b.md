# EVAL — wycinek R00 i pełny dokument

2026-12-18 · [Metoda i klucz](../../IT-0001/plan.md) · [A](../../IT-0001/eval/answer-a.md) · [B](answer-b.md)

W obu próbach osobna sesja bez historii dostała identyczne pytanie, limit 300 słów i instrukcję odczytu jednego pliku o nazwie START.MD przez RTK. B otrzymała wyłącznie [pakiet 19 wycinków](../sg/context-b.txt) w osobnym katalogu. Kopia odpowiadała SHA-256 `c3f58251a829d596026f86597b19d5c82999aea5e58819a3fe67166b4bfd599c`. Model i ustawienia pozostawiono domyślne. Izolacja przez instrukcje, bez systemowej blokady odczytu. Odpowiedź zapisana przed oceną.

| Wejście | Bajty UTF-8 | Tokeny pomocniczego kodowania | DEV-03 |
|---|---:|---:|---:|
| A · pełny START.MD | 108 678 | 29 903 | 8/8 |
| B · kontekst R00 | 5 535 | 1 688 | 8/8 |

Porównanie treści plików daje 94,91% mniej bajtów i 94,36% mniej tokenów według tiktoken 0.14.0, o200k_base, encode_ordinary, odczyt przez read_bytes().decode("utf-8") z zachowaniem zakończeń wierszy. Model mógł wyszukiwać fragmenty obu plików. Rzeczywista liczba przekazanych tokenów narzędzi, koszt sesji i czas pierwszej poprawnej czynności pozostają nieznane (DEV-01 i DEV-02 NOT RUN).

**Punktacja B** — po jednym punkcie za przypięcie i build frameworka, AOT-01 z typowaną operacją, ConPTY z potomkiem, ciągłość przy odłączeniu i utracie klienta, CPU z oknem i tolerancją, odmowę przed wznowieniem z brakiem znacznika i sprzątaniem, syntetyczny test limitu commit oraz odróżnienie wyników ModuleApps od AL z zachowaniem logów. Opis stanu dotyczy wejściowej specyfikacji, sprzed bieżących testów.

**Granica wniosku** — obie odpowiedzi w jednej parze prób były kompletne. Wyciąg jest celowany w R00 i wykorzystuje ręczne powiązania oraz ustaloną listę sekcji. Ocena niezależnego doboru kontekstu dla innych zadań i kosztu kontynuacji wymaga dodatkowego pomiaru.
