# IPC-02 · procesy i uprawnienia b6

[Plan cyklu klienta](process-plan.md) · [Plan nadzorcy](control-plan.md) · [Przegląd b5](../review/policy.md) · [Recenzja nadzoru](../review/control.md)

## Kontrprzykład

Test na zachowanych źródłach b5 po siedmiu krokach, wyjściu klienta i udanym pomiarze z wcześniej znanego procesu, zakończył się [błędem](b5-peer.log) z kodem 1. Nowy odczyt polityki dla zakończonego procesu wciąż wydawał uprawnienie. To dowód pozostawienia wpisu w pamięci, bez dowodu jego użycia przez inny proces. Sprawdzenie z kroku przyjęcia połączenia zwracało wynik dla rozpoznanego klienta przed uprzątnięciem innych wpisów.

W b6 przy kolejnym połączeniu znanego procesu przeglądamy także inne zachowane uchwyty. Gdy w historii jest tylko ten sam proces, dodatkowy przegląd jest zbędny. Podczas bezczynności rekord może pozostać do następnego przyjęcia lub zamknięcia właściciela. Nie usuwamy cofniętych nadań dla wciąż żywego klienta. Koszt w najgorszym przypadku rośnie liniowo do 4096 wpisów.

[Managed](../build/b6-unit.log) i [AOT](../build/testaot-b6.log) potwierdzają usunięcie, cztery odmowy w osobnym procesie, stan display 2, 4, 7, 8. Odrębny test tego samego obrazu z rzeczywistymi połączeniami i barierą potwierdza sześć odmów i dwa efekty 1, 4. Próba kolejki zmienia również maskę całej generacji i przywraca ją przed zdjęciem bariery. [Niezależna powtórka](../review/repeat-policy.md) potwierdziła cykl końca życia 4/4. Pozostałe przypadki w recenzji sprawdzono na podstawie kodu i logów.

## Próba na opublikowanych programach

[Obserwacje](b6.jsonl) · [Kontrola](b6.log) · [Manifest](../run-b6/manifest.json) · [Odmowy przy różnych obrazach](../peers-b6.log)

| Przebieg na każdym EXE | Sukcesy | Odmowy |
|---|---:|---:|
| none, both, status, none, measure, both | 6 | 6 |
| none, both, niedozwolone słowo | 2 | 4 |
| none, both, zbyt długi wiersz | 2 | 4 |
| none, both, zamknięte wejście | 2 | 4 |

Wszystkie osiem procesów zakończyło się bez wymuszania wyjścia. Po błędzie lub EOF polityka pozostawała zamknięta. Ponadto w każdym trybie odmówiono uruchomienia nadzoru z wejściem DEVNULL. W próbie cyklu rodzic pozostawiał potok otwarty do końca życia właściciela. Po recenzji oczekiwanie na potwierdzenie otrzymało limit jednej sekundy, a test sprzątanie ograniczone do własnego procesu. Pełnego potoku wyjściowego nie symulowano. Odczyt stanu modułu po odmowie dostępny jest w procesie testowym. W opublikowanym CLI sprawdzamy kod i wynik oraz przyjęcie dozwolonego polecenia w tej samej generacji.

Odtworzenie z katalogu AL wymaga polecenia `rtk proxy python -B tools/r01/verify_policy.py docs/evidence/IT-0010B/run-b6/manifest.json docs/evidence/IT-0010B/policy/b6.jsonl`. Logi zawierają odpowiedzi poprawnych wywołań i znormalizowane kody odmowy po ścisłym sprawdzeniu stderr. Dla odmowy CLI nie zwraca identyfikatora żądania.
