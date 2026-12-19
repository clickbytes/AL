# Następna praca w R00 i SG04

2026-12-18 · Karta robocza po [IT-0008](results.md). Właściciel kolejnej próby przed implementacją dopisuje czas rozpoczęcia, wersje, identyfikator przebiegu, skróty wejść oraz ostateczne warunki oceny. Prób opisanych niżej jeszcze nie wykonano.

## AL/task/R00-session — rozdzielenie rezerwacji i commit

**Pytanie.** Czy zarezerwowanie całej przestrzeni adresowej przed stopniowym przyznawaniem pamięci zmienia obserwowany skok PeakJobMemoryUsed przy odmowie? W [poprzednich parach](memory/results.md) skok wynosił 8 404 992 B przy żądaniu 8 388 608 B. Po odmowie [mniejsze żądanie](retry/results.md) nadal się powiodło.

- Wariant A zachowuje jednoczesne MEM_RESERVE i MEM_COMMIT dla każdego bloku. Wariant B rezerwuje raz zakres dla 52 bloków i przyznaje porcje na kolejnych wyrównanych adresach. Oba dotykają każdej strony. Sprawdzić stan po rezerwacji, przed ostatnim sukcesem, po nim, przy odmowie i przy zwolnieniu. Oddzielić błąd rezerwacji od błędu commit.
- Trzy pary AB, BA, AB w izolowanych sesjach. Zachować limity job 384 MiB i CPU 5%, rozmiar porcji 8 MiB, najwyżej 416 MiB prób commit oraz warunki zapasu pamięci z [IT-0005](../IT-0005/plan.md). Śledzić oba procesy po uchwytach. Przy utracie kontroli lub błędzie sprzątania nie uruchamiać kolejnej grupy.
- Hipoteza robocza. Przy obu sposobach przyznawania przyrost szczytu podczas odmowy pozostanie zbliżony do jednej porcji, mimo braku wzrostu prywatnego commit procesów. Przed pomiarem określić tolerancję, sprawdzić właściwości API i opracować niezależną obserwację zobowiązań. Brak impulsu w wariancie B byłby podstawą do dalszej analizy sposobu alokacji.
- Zachować rozdzielne wyniki eksperymentu oraz pierwotnego progu. Nie odejmować automatycznie rozmiaru odrzuconego żądania od raportowanego szczytu. Żaden wynik nie zmienia wstecz werdyktu GOV-03.

## SG04 — aktualność przekazania

[Dotychczasowe próby](handoff/results.md) potwierdziły, że dwie różne wersje zadania mogą jednocześnie odpowiadać zawartości swoich plików. W następnym teście zapisać wskaźnik aktualnego manifestu, jego skrót i skrót poprzednika. Dwa procesy startują od tej samej wersji. Pierwsza poprawna publikacja aktualizuje wskaźnik. Druga otrzymuje konflikt i nie nadpisuje nowszej notatki. Przerwanie zapisu przed podmianą musi pozostawić poprzedni komplet czytelny. Zachować też odczyt historyczny z wyraźnym oznaczeniem wersji.

Wybór bieżącej wersji ma być odrębny od sprawdzania bajtów plików. Wersja historyczna może mieć nienaruszone wejścia przy istniejącym nowszym przekazaniu. Testy powinny obejmować brak wskaźnika, uszkodzony skrót, brak pliku, zmianę źródła i dwóch równoległych autorów.

## Pozostałe warunki

[Próba AOT-01](aot-offline/results.md) wymaga niezależnego obrazu Windows bez współdzielonego .NET. [CG07](../../adr/CG07.md) wymaga decyzji użytkownika przed utworzeniem indeksu i pomiaru rzeczywistej ścieżki dodatniej. Nie są to zależności opisanych wyżej prób AL i SG04.
