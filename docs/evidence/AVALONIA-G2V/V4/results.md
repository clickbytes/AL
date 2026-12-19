# V4 · paleta, Commands, Find

Windows Native AOT · Carbon · 19.12.2026 · [Plan](../../../plans/AVALONIA-G2V-V4-V7.md)

| Narzędzie | JS | V3 symulacja | V4 żywy PowerShell |
|---|---|---|---|
| Paleta | [JS](js-palette.png) | [V3](v3-palette.png) | [V4](palette.png) |
| Commands | [JS](js-commands.png) | [V3](v3-commands.png) | [V4](commands.png) |
| Find | [JS](js-find.png) | [V3](v3-find.png) | [V4](find.png) |

Makietę uruchomiono w Chrome z pustego startu i otwartą sesją PowerShell, po ukryciu paska demonstracyjnego. V3 to izolowany harness Avalonia Headless. V4 pochodzi z PreviewProbe na rzeczywistym hoście. Widok 1920 × 1050. Paleta 520 DIP, pole 28 DIP, wiersze 22 DIP. Zaznaczenie listy w V4 jest bardziej niebieskie. Commands ma jawną akcję Preview i rzeczywiste możliwości rejestru. Find pokazuje najnowszy wynik i wyszukuje w dostępnej historii.

[Podgląd](commands-preview.png) · [Odmowa po zmianie celu](commands-denied.png) · [Find po prawej](find-right.png) · [Panele](workspace.txt)

Próby D1–D4 przeszły podczas integracji. Pierwsze R 8683a647 miało 7/8. Vim spodziewał się odmowy dopiero przy wykonaniu. Teraz wymaga dezaktywacji przed kliknięciem, odrzucenia wymuszonej akcji oraz zachowania procesu i tekstu po odzyskaniu kontroli. Drugi [pełny przebieg](summary.json) 8/8 i [WindowRecovery](WindowRecovery.txt) PASS. Weryfikacja obejmuje jedenasty wiersz, pustą listę, przejście paleta → Commands, Escape, rozmiar PTY, Unicode, izolację obu powłok i ponowne skuteczne wejście. Fizyczne DPI oraz ręczna ocena myszy pozostają w V7. Następny krok V5.0.
