# IT-0003 — interakcja, odtwarzanie i zależności

2026-12-18 · [Plan](plan.md) · [Roadmapa](../../ROADMAP.md)

**Wynik AL/01 PASS w zakresie PTY-01.** Dwa niezależne procesy przyjęły różne znaki, potwierdziły rozmiary i obsługę Ctrl+C, a następnie poprawnie zakończyły pracę. Prowadzący ponownie opublikował prototyp managed win-x64 i wykonał [własną próbę](review-pty.json) według [instrukcji autora](al/pty.md). Odczyt i sterowanie sesją mają oddzielne odpowiedzialności.

**VT.** [Analiza pakietów](vt-comparison.md) doprowadziła do [próby XTerm.NET](vt/results.md) oraz [bezpośredniego porównania z Devolutions Core](vt-alternative/results.md). Powtórzenie na własnym strumieniu przez prowadzącego dało PASS dla [odtworzenia XTerm.NET](review-vt.log) oraz identyczny tekst wyniku obu natywnych programów Compare. Zgodność kontrolowanych stanów nie przesądza o pełnej zgodności renderera. Przygotować w IT-0008 test szerokich znaków oraz ponownego rozłożenia wierszy.

**SG02/03 PASS w zakresie wzorca.** [Raport](sg/results.md). Prowadzący powtórzył 14 testów, obejmujących odczyt z Git i pliku oraz zmianę nazwy. Własne próby wykryły możliwość zmiany kolejności przez podmianę numeru punktu. Po poprawce CLI odrzuca zły numer, zmienioną sekcję, brak celu i cykl. Kilka logicznych adnotacji może wskazywać ten sam fragment. Przypisanie właściwego znaczenia nadal wymaga recenzji.

**CG02 PARTIAL.** [Tożsamość w ekstraktorze](cg/results.md). Sprawdzono cztery języki w pamięci. Zmiana numeru wiersza wpływa na ID. Do pełnego pomiaru usunięć i przebudowy pozostaje próba na zatwierdzonym indeksie.

**Przekazanie** — uruchomić kontrolowany start w IT-0004, zachować wejścia do regresji PTY-01. SG04 może korzystać ze sprawdzonego planu. Brak pełnego indeksu wyłącza wnioski o resolverze.
