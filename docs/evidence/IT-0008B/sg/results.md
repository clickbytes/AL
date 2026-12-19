# SG04-B01 · wersjonowanie przekazania

**IT-0008B, 2026-12-18, PASS w próbie autora na danych kontrolnych.** [Warunki ustalone przed implementacją](plan.md), [instrukcja CLI](../../../../tools/SoftwareGraph/README.md), [pierwsze zapisane powtórzenie](check-01.log) i [powtórzenie po recenzji](check-02.log). W logach nazwę katalogu tymczasowego zastąpiono przez %TEMP%. Nie używano właściwego magazynu przekazania AL.

## Wynik

Pierwszy przebieg spełnił warunki prerejestracji, 8/8 testów publikacji. Dodano kontrole utraty wskaźnika, przerwania pierwszej publikacji, powrotu do wcześniejszej treści i konfliktu z istniejącym plikiem archiwum. Kompilacja Release zakończyła się bez ostrzeżeń. W ostatnim przebiegu [testy historii](../../../../tools/SoftwareGraph/verify_handoff.py) 11/11, [regresje resume](../../../../tools/SoftwareGraph/verify_resume.py) 8/8 oraz [testy sugestii](../../../../tools/SoftwareGraph/verify_suggestions.py) 4/4.

| Próba | Obserwacja |
|---|---|
| Odczyt i historia | Bez wskaźnika NO_POINTER. Po opublikowaniu drugiej wersji pierwsza zwraca HISTORICAL przy inputStatus CURRENT. Po zmianie starej notatki inputStatus STALE, bez brief. Bieżące przekazanie nadal dostępne. |
| Dwóch autorów | W każdej z pięciu par dwa osobne procesy dotnet miały tę samą oczekiwaną wersję. Jeden zwrócił PUBLISHED i kod 0, drugi CONFLICT i kod 4. Wskaźnik, treść, SHA-256 manifestu i poprzednik zgodziły się z obliczeniami w Pythonie. Po pięciu parach sześć archiwów wraz z początkowym i jeden wskaźnik. |
| Przerwanie zapisu | Osobna kompilacja z HANDOFF_CRASH_TEST zatrzymała proces po zapisaniu i opróżnieniu bufora pliku tymczasowego wskaźnika, tuż przed File.Move. Proces testowy sprawdził odczyt i wymusił zakończenie autora. Przy pierwszej publikacji nadal brak wskaźnika. Przy aktualizacji poprzedni wskaźnik identyczny bajtowo. Nieopublikowana wersja NOT_PUBLISHED. Ponowienie obu zapisów zakończone poprawnie. |
| Powrót do treści | Dla sekwencji A → B → A ostatnia wersja różni się od pierwszej. Próba zapisu oparta o pierwszą A kończy się konfliktem. Usunięcie roboczej kopii manifestu nie usuwa archiwum. |
| Uszkodzenie lub brak | Zmiana źródła dała STALE, usunięcie MISSING. Żadna próba nie ujawniła brief ani nie podmieniła wskaźnika. Wykryto uszkodzenia wszystkich trzech pól wskaźnika, usunięcie lub modyfikację poprzednika i niezgodne archiwum pod nazwą nowej wersji. Nie nadpisano istniejących danych. Po utracie wskaźnika z dwiema wersjami odrzucono ponowne rozpoczęcie od none. |
| Ścieżki | Wyjście poza ROOT, strumień alternatywny, wejście w magazynie, junction i link twardy do wskaźnika odrzucone. |

## Ocena

[Wybór wersji](../../../../tools/SoftwareGraph/Handoff/History.cs) przechodzi od current.json wyłącznie po sprawdzonym łańcuchu. [Usługa](../../../../tools/SoftwareGraph/Handoff/HandoffService.cs) przekazuje treść zweryfikowanego manifestu do istniejącej kontroli bajtów. Sam manifest publikowany jest jako kopia. Pliki źródłowe i dowody pozostają na dysku. [Zapis](../../../../tools/SoftwareGraph/Handoff/AtomicFiles.cs) trzyma blokadę autora podczas porównania wersji i podmiany.

Decyzja autora to użycie lokalne z osobną notatką dla każdej wersji. Niezależny odbiór i publikację prowadzi koordynator. Próba dotyczy współpracujących autorów na tym samym komputerze Windows, bez nieufnej równoczesnej zmiany struktury katalogów. Nie sprawdza zaniku zasilania ani kontroli uprawnień. Zastąpienie całego magazynu wcześniejszą spójną kopią wymaga zewnętrznego punktu odniesienia do wykrycia. Odczyt przegląda cały łańcuch, więc przed rozszerzeniem zastosowania warto zmierzyć koszt dla dłuższej historii.

## Dodatkowa kontrola CG05 po recenzji

W zainstalowanej paczce 1.6.7 funkcja groupDefinitions w lib/dist/graph/symbol-lookup.js (95–115) przy braku dopasowania pliku zachowuje wszystkie definicje. W lib/dist/bin/codegraph.js (2002–2006, 2051–2053) pole file nadal zawiera argument operatora, obok flagi filteredOut. [Adapter](../../../../tools/SoftwareGraph/Adapters/CodeGraphReader.cs) zwraca PARTIAL bez sugestii, gdy flaga jest prawdziwa. Wymaga jej także przy pozornie zgodnym celu. Brak flagi daje INVALID_RESPONSE. Potwierdzono to na kontrolowanych procesach, bez tworzenia indeksu. Do odtworzenia po kompilacji z README użyć `rtk proxy python tools/SoftwareGraph/verify_suggestions.py $cli`.
