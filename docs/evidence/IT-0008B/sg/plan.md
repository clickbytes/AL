# IT-0008B · SG04 · próba SG04-B01

Prerejestracja 2026-12-18, start 14:11:34 UTC. Windows x64, SDK 10.0.403, Python 3.14.7. [Karta zadania](../../IT-0008/next.md). Wejścia sprzed implementacji, SHA-256 oryginalnych bajtów

| Wejście | Skrót |
|---|---|
| IT-0008/next.md | c298f2f4ba6c4eed69c980307c95b1809cdedbaa577df7ea5a122206193e7a21 |
| Resume.cs | c475fd01eb5c88fc0e7db255d6fc1e1dcef0ee2ccba33e55c39045fa87739dbe |
| WorkspaceFiles.cs | 8a95129e3c5d32fd4d7bdfbd50a0cd7b9b5d0f59421739c8e3e9303cf1632bce |
| Program.cs | 5510542f773314c4d597c923ba1c82cec718dff955ab1f3e8b16600141987208 |
| START.MD | 6601389b9a0fac6db0d5fa9d48fdf13060e914d166232265425c3bf7876194a7 |

**Hipoteza.** Jedna sekcja krytyczna obejmująca porównanie oczekiwanej wersji i atomową podmianę wskaźnika wykluczy utratę nowszej notatki. Sama weryfikacja skrótów plików tego nie zapewnia.

**Warunki odbioru** na niezależnych danych w TEMP przed użyciem w AL

1. Bez wskaźnika brak domyślnego wyboru. Po dwóch publikacjach wskazany jest drugi komplet, odczyt pierwszego jest jawnie historyczny mimo zgodności obu zestawów. Skróty wersji i powiązanie poprzednika sprawdzone niezależnie od kodu CLI.
2. W pięciu parach osobnych procesów podających tę samą oczekiwaną wersję każdorazowo jedna publikacja, jeden konflikt, wskaźnik prowadzi do zwycięzcy i brak nadpisania archiwum.
3. Po przerwaniu procesu przed podmianą wskaźnika poprzednia wersja jest czytelna, niedokończona wersja nie jest historią. Powtórzenie może doprowadzić zapis do końca.
4. Uszkodzenie skrótu lub archiwum, brak pliku, zmiana źródła i nieufne ścieżki nie mogą ujawnić notatki jako bieżącej. Nieprawidłowa publikacja nie zmienia wskaźnika. Testować również linki i ścieżki poza katalogiem.
5. Powtórzyć wcześniejsze testy resume. Zachować brak zmian w danych historycznych. Osobno opisać granice atomowości, kontroli ścieżek i zaufania.

Autor wykonuje próby na wzorcu, prowadzący niezależnie recenzuje i publikuje właściwe przekazanie.
