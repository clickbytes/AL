# AL Home w Avalonia

Logo AL i Ctrl+Shift+H otwierają Home. Escape i przycisk powrotu przywracają wybrany ekran i fokus. Górne karty reprezentują sesje robocze, a drugi pasek reprezentuje ich ekrany. Widoki zarządzania mają własną nawigację. Polecenia w Explorerze i palecie prowadzą do tych samych stron.

[Paleta poleceń, zakresy i skutki operacji](AVALONIA-COMMAND-PALETTE.md)

Samodzielne okna Avalonia używają wspólnej klasy `AlWindow`. Główne okno wstawia wspólne przyciski i obszar przeciągania obok kart. Resource Manager, Pane workspace i podgląd archiwum używają gotowego paska z tytułem. Dialogi osadzone w oknie zachowują obsługę przez `AlDialogHost`.

Na Windows wspólna rama rozszerza obszar klienta do górnej krawędzi. W teście normalnego okna różnica między górą obszaru klienta a górą ramy wyniosła 0 px. Win32 nadal rozpoznał górną krawędź jako uchwyt zmiany rozmiaru.

```mermaid
flowchart TD
    A["Home i rozdzielenie nawigacji"] --> B["Ustawienia z kategoriami i wyszukiwaniem"]
    A --> C["Podsumowanie sesji i szybki powrót"]
    D["Próbki CPU terminali"] --> E["Agregacja ekranu i sesji"]
    E --> F["Wskaźniki CPU na kartach"]
    B --> G["Preferencje wskaźników"]
    F --> G
    C --> H["Podgląd układu sesji"]
    F --> V["Odbiór Avalonia i Native AOT"]
    C --> V
    B --> V
```

W pierwszej iteracji integrujemy nawigację, istniejące narzędzia, podsumowanie, ustawienia oraz wskaźniki CPU. Ustawienia wskaźników, podgląd układu po najechaniu i sygnały aktywności mają własne zadania odbioru. Aktualne zużycie pamięci wymaga osobnego odczytu. Szczytowe użycie pamięci zachowuje swoją nazwę.

Pasek CPU pokazuje sumę zaobserwowanego użycia względem sumy limitów terminali. Wspólny limit domeny wymaga osobnego pomiaru. Jeśli choć jednego terminala w grupie nie można wiarygodnie zmierzyć, pasek pozostaje ukryty. Rozszerzenia otwierają istniejący dialog z poziomu Home.

## Odbiór

- Otwórz Home z logo i skrótu. Po Escape potwierdź fokus terminala.
- Otwórz Resources, Layouts i Sessions także z istniejących punktów wejścia. Potwierdź, że przejścia zachowują proces, wybrany ekran i zapisany układ.
- Sprawdź kategorię i wyszukiwanie ustawień oraz zmianę motywu w istniejącym terminalu.
- Sprawdź wskaźniki na sesji i ekranie przy braku próbki, prawidłowej próbce i zmianie hosta. Uwzględnij motyw jasny oraz wysoki kontrast.
- Uruchom próbę podglądu natywnej paczki i pełną regresję Windows.
