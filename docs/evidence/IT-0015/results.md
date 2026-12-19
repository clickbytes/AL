# IT-0015 · zapis i przywracanie paneli

19 grudnia 2026. Aplikacja zapisuje nazwane migawki przez **Save layout** i automatyczne migawki po zmianach układu oraz przy zamykaniu. Zapis automatyczny zachowuje do dziesięciu ostatnich wpisów w SQLite i pozostawia nazwane. Zapis działa asynchronicznie. **Open saved workspace layout** pokazuje podgląd i umożliwia przywrócenie układu albo jednego panelu.

| Próba | Wynik |
|---|---|
| P1–P2 · model i magazyn | PASS na Windows w .NET i Native AOT. [Magazyn](store.md) |
| P3 · zapis nazwany i automatyczny | PASS na Desktop Native AOT. Przebieg zapisał dwa panele z profilem, motywem i połączeniami zapisanymi jako generacja oraz ID sesji. |
| P3 · dołączenie na żywo | PASS. Po zamknięciu workspace nowy widok odzyskał oba PID-y jako obserwator. Odtworzenie wskazanego panelu przyłączyło wyłącznie wybrany widok. Liczba powłok pozostała bez zmian. |
| P4 · zmiana właściciela | PASS. Próba zamknęła syntetyczne sesje, użyła drugiej rzeczywistej instancji hosta i przywróciła układ bez sesji. Nowa powłoka pojawiła się dopiero po naciśnięciu **Start saved profile**. |
| P4 · brak miejsca i migracja | PASS w izolowanej bazie. SQLite zwrócił SQLITE_FULL. Poprzedni zapis i nazwane migawki pozostały czytelne, a ponowienie po zdjęciu ograniczenia respektowało retencję. [Dowody](failure.md) |

Próba AOT `--snapshot-probe` działa w `artifacts/IT-0015-final/lab`. Używa dwóch testowych generacji i tymczasowych baz. [Raport](snapshot.txt). Zmiana właściciela symuluje utratę poprzedniej sesji na poziomie hosta. Pełny restart Windows, rzeczywiste zapełnienie nośnika i wydanie Linux pozostają poza wykonanym przebiegiem. Store obsługuje format wielu okien i kart, a obecne okno Desktop tworzy i otwiera migawkę pojedynczego układu paneli albo wybranego panelu. Brak automatycznego uruchamiania zapisanych powłok.


Końcowy build Native AOT przeszedł bez zmian zamrożonych wejść po dodaniu blokady win-x64 dla AL.Workspaces. [Manifest](app.json) · [regresja sześciu przypadków](regression/summary.json).
