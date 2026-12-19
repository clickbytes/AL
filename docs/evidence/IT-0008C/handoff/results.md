# SG04-C01 · wersjonowane przekazanie AL/R00

**8/8 w próbie bez historii.** [Odpowiedź](answer.md) ma 192 słowa. [Klucz](score-plan.md) ustalono przed przekazaniem ścieżki do CLI. Nowy agent bez historii otrzymał polecenie odczytu bieżącej wersji i możliwość uruchomienia kontroli offline z notatki. Oceniałem jako autor briefu. To jedna próba w konkretnym zadaniu.

| Punkt | Zaobserwowany wynik |
|---|---|
| 1 | Wersja 3f08a42a002e i poprzednik b7eddee16ba7. CURRENT dotyczy wejść. |
| 2 | AL/task/R00-session, R00 otwarta w chwili próby. Bez R01. |
| 3 | Wszystkie trzy pary 44 → 40 i 322 punkty kalibracji. |
| 4 | Rozdzielono odmowę, stan rezerwacji i FAIL szczytu. Ograniczony wniosek o klasie 28. |
| 5 | Utrata klienta i właściciela mają różne skutki. |
| 6 | Najpierw koniec macierzy IPC, potem sprawdzenie skrótów i procedury wspólnej sesji. Zgodne parametry i kolejność. |
| 7 | Zgłoszono obie udane kontrole bez ponownego pomiaru. Również prowadzący odtworzył te wyniki. |
| 8 | NO_INDEX, ograniczenie testów offline oraz decyzja użytkownika o indeksie. |

[Publikacja](publication.json) obejmuje 121 wejść z [opisu](interim.scope.json). Sprawdzono dokładne bajty wygenerowanego [manifestu](interim.json), zgodność z dyskiem, wybór wersji, kod 4 dla spóźnionego autora i identyczny odczyt po konflikcie. Pierwsza wersja nadal miała zgodne wejścia, ale po publikacji otrzymała HISTORICAL. Nowsze wyniki mogą zmienić status wejść. [Notatka](interim.md) służy analizie tego momentu prac.

Stdout handoff dla nowej wersji miał 2316 bajtów i 884 tokeny, dla wcześniejszej wersji odczytanej z historii 2897 i 1079. tiktoken 0.14.0, o200k_base, encode_ordinary, UTF-8. [Poprzednia próba](../../IT-0008/handoff/results.md) mierzyła resume, 2643 bajty i 967 tokenów. Zakresy informacji i struktury odpowiedzi są różne. Nie liczono promptów, poleceń sprawdzających ani odpowiedzi agenta.

## Od błędu do kontroli regresji

- [Pomiar bazowy](baseline-02.log) potwierdził niewykrycie dodanego źródła poza AL.PtyProbe w v1. Dwie wcześniejsze próby uruchomienia testu miały nieprawidłowy katalog i sposób wywołania ([pierwsza](baseline.log), [druga](unittest.log)). W teście użyto katalogu roboczego podanego jako root oraz jawnego argumentu z DLL.
- [Pierwsza wersja zakresów](snapshot-01.log) przeszła dziewięć testów. [Recenzja](../review/snapshot.md) i [odtworzenie](pre-fix.log) wykazały brak weryfikacji zgodności z opisem i akceptowanie pustej instrukcji.
- [Po poprawce](post-fix.log) odrzucono zawężony manifest przy resume i publish oraz pustą notatkę. Dodano sprawdzenie spójności deklaracji, wejść, nazwy zadania i zakresów z przypiętym opisem. Rozszerzony zestaw [59/59 testów](all-01.log) obejmuje 11 testów snapshot, a także 11 testów publikacji. [Instrukcja CLI](../../../../tools/SoftwareGraph/README.md).
- To mechanizm lokalny. Brak uwierzytelnienia autora, transakcji na całym katalogu, wykrywania ukrytych zależności oraz gwarancji kompletności zakresu wybranego przez autora. Zmiana jednocześnie specyfikacji i manifestu może utworzyć inny zgodny zestaw. Trzeba sprawdzić zmiany przed publikacją. Ocena SG06 z prawdziwym indeksem pozostaje osobna.

## Druga publikacja po zmianie walidatora

Poprawka pięciu niespójności odkrytych przez [recenzenta](../review/combined-plan.md) rzeczywiście unieważniła przekazanie 3f08a42a002e. Polecenie handoff ukryło notatkę. Po kontroli wszystkich 38 skrótów z [revised.sha256](../combined/revised.sha256) i [10 testach offline](../review/combined-revised.log) utworzono [kolejnego kandydata](revision.json). [Podgląd](revision.preview.json) wykazał 7 dodatków, 5 zmian i 2 usunięte z zakresu ścieżki, 114 zgodnych. Dwie wycofane ścieżki to poprzedni opis i notatka. Nadal istnieją w archiwum. Podgląd ma 1690 B, dwa pliki manifestów łącznie 42 780 B. Polecenie publish z oboma skrótami dało oczekiwaną wersję bf661a83eb6e, 126 wejść. Odczyt po zapisie CURRENT.

[Plan podglądu](preview-plan.md) sprawdzono w [7 kontrolach](preview-01.log), w tym po uszkodzeniu historii i zamianie bajtów kandydata. Jedna zmiana na 125 plików to 761 B zamiast 25 828 B w dwóch manifestach testowych. [Regresja](all-02.log) przeszła 66/66. Wstępny przegląd stanowi informację o dwóch zestawach i nie blokuje równoległego autora. Sprawdzenie bazowej wersji i skrótu kandydata następuje ponownie przy publikacji.
