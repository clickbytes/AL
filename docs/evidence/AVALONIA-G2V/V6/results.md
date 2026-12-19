# V6 · Settings i Layouts

Windows Native AOT · Carbon · 19.12.2026 · [Plan](../../../plans/AVALONIA-G2V-V4-V7.md)

| Narzędzie | Makieta | PowerShell na Windows |
|---|---|---|
| Settings | [JS](js-settings.png) | [Avalonia](settings.png) |
| Layouts | [JS](js-layouts.png) | [Avalonia](layouts.png) |

[Pełna regresja](summary.json) 8/8, [izolacja](workspace.txt) i [WindowRecovery](WindowRecovery.txt) PASS. Po pierwszym przebiegu 4a612e04 przegląd wskazał blokadę wejścia podczas przejścia, nieaktywną kartę, stan zapisu i raport częściowego odtworzenia. W drugim przebiegu 4a757cb9 potwierdzono ponowne otwarcie Settings bez duplikatu, Escape, Midnight → Carbon, zapis nazwanego układu, podgląd, otwarcie panelu i całego zapisu w nowym oknie obserwatora z tym samym PID, powrót do oryginalnego właściciela, Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+Shift+W i ponowne pisanie. Próba dotyczy jednego panelu w zapisanym układzie. Osobny snapshot-probe sprawdza również podziały i wymianę właściciela.

Testy Desktop obejmują odpowiedzi A i B w odwrotnej kolejności, odświeżenie po zmianie limitu, wyjście obserwowanej sesji, zamknięcie i stary numer aktywacji. DesktopDpi wywołał symulowane kliknięcia we wszystkich ośmiu motywach przy 100/150/200%. W odróżnieniu od makiety tylko istniejące preferencje są edytowalne. Usuwanie zapisów wymaga osobnego API. Przejdź do odbioru V7.
