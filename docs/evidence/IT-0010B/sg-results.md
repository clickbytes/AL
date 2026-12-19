# S1–S5 · SoftwareGraph w IT-0010B

[Wyniki 91 testów](sg-integrated-02.log) · [Wybór źródeł](sg-scope/results.md) · [Rezerwacje plików](sg-conflicts/results.md) · [Zegar decyzji](sg-conflicts/time-results.md) · [Instrukcja](../../../tools/SoftwareGraph/README.md)

## Ustalenia

Weryfikacja 11 zestawów dała 90 testów w pierwszym i 91 w drugim przebiegu, wszystkie zaliczone. Występują różnice w liczbie przypadków względem historycznego podsumowania b4. Podstawą dzisiejszych liczb są linie Ran w każdym logu. Testy z wyłączonym indeksem zwracają NO_INDEX. Nie wprowadzono indeksu CodeGraph, forka ani wpisu submodułu. SG06 nadal wymaga danych z indeksu i oddzielnej oceny, SG07 czeka.

Dwa odczyty odtworzonego przekazania b4 przez [dawne CLI](sg-scope/legacy-b4.log) i [nowe CLI](sg-scope/modern-b4.log) przechodzą na kopii 287 plików i czterech wersji. Brak poprzednika uniemożliwia użycie notatki. Przywrócenie rekordu przywraca CURRENT. Dawna specyfikacja nie wykrywa nowych podkatalogów, również po aktualizacji samego czytnika.

## Próba nowej wersji na kopii

[Opis próbny](handoff/trial.scope.json) · [Podgląd różnic](handoff/trial.preview.json) · [Kontrola](sg-scope/trial-01.log). Podgląd wykonano na konkretnym stanie prac przed zakończeniem testów b9 i redakcją raportów. To historyczny przykład. Nie należy go publikować na aktualnym drzewie.

Nowy opis włącza rekursję dla całych src i tests oraz narzędzi r01 i SoftwareGraph. Zachowuje poprzednie istotne wejścia i dodaje wspólny plan. W próbie 239 plików doszło, 26 zmieniło treść, ze śledzonego zakresu wypadły dwie pozycje zastąpione nową notatką i opisem poprzednio przechowywanymi pod nazwą current. Poprzednik pozostał w łańcuchu.

Po sprawdzeniu skrótów wszystkich 524 plików opublikowałem próbę w katalogu tymczasowym z pełną historią. [Test kopii](../../../tools/SoftwareGraph/verify_workspace.py) odtworzył pięć rewizji, odrzucił przerwany łańcuch, wykrył nowe źródło zarówno w src, jak i w narzędziu, pominął artefakty w bin i obj. Usunięcie znanego pliku wywołało MISSING, po odtworzeniu CURRENT. Przy różnej wielkości liter drugie zadanie nie przejęło wspólnego pliku. Odmienny zakres przeszedł, a po zamknięciu pierwszej rezerwacji jej plik trafił do kolejnego zadania. Zmiany w magazynie rezerwacji nie unieważniały notatki.

Kryteria funkcjonalne zakresów i kolizji spełnione w lokalnym pilocie Windows. Nie jest to globalna blokada systemu plików. Deklaracje wymagają współpracy klientów, istniejących katalogów i przewidywalnych nazw. O zgodności bieżącej wersji decyduje osobna kontrola po lokalnej publikacji.
