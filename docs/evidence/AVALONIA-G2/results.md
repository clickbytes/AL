# Avalonia G2 · wyniki wdrożenia

Zakres to główne okno Windows x64, karty i panele, przegląd sesji i zasobów, Commands i wyszukiwanie, ustawienia oraz migawki. [Plan i macierz odbioru](../../plans/AVALONIA-G2.md).

| Próba | Wynik |
| --- | --- |
| Desktop, Commands Parser, Commands Registry, Workspaces | PASS. Obejmuje model układu, wyszukiwanie i Unicode, restart po zapisie preferencji, SQL i błąd zapisu migawki. |
| DesktopDpi | PASS przy 740 × 440 DIP, 100%, 150% i 200% w Avalonia Headless. |
| HTML i weryfikatory r02 | PASS, odpowiednio 6 i 9 prób. |
| Końcowa paczka Native AOT | [Pełna regresja 8/8](summary.json), bez pominiętych scenariuszy. |

Natywna próba układu otwiera drugą sesję w głównej ramie, sprawdza dwa PID-y, wybór celu skrótem i izolację wejścia. Osobny przebieg pomocniczego okna nadal sprawdza układ 2×2, zmianę właściciela, swap, move i odłączenie. Próba migawek odtwarza główne okno z dwiema kartami, ponownie łączy się z żywymi procesami i zapisuje zrekonstruowane drzewo w SQLite.

## Końcowa paczka

- Aplikacja: `artifacts/AVALONIA-G2-verified-a28f40f9247445b7ad6033272c845b81/app/AL.Desktop.exe`.
- Manifest aplikacji: `16b6f3eb33a7a34b773e1eb07531d007f8cd8f8568a331ceb6fa14d89634cc20`.
- [Próba paneli](workspace-probe.txt) · [Próba migawek](snapshot-probe.txt) · [Zrzut z próby Preview](preview.png).
- Wszystkie 154 wejścia publikacji odpowiadają bajtom w repozytorium.
- Po niezależnym przeglądzie poprawiono przeniesienie jedynego przywróconego panelu, zachowanie pozostałych paneli po zakończeniu głównej sesji i możliwość ponowienia przyłączenia w migawce.

[Pierwszy WindowRecovery](window-recovery-first.txt) zakończył się timeoutem po pauzie UI podczas oczekiwania na odbudowę obrazu. [Powtórka](window-recovery-retry.txt) i [potwierdzenie](window-recovery-confirmation.txt) przeszły na tej samej instrumentowanej binarce, za każdym razem z nową izolowaną instancją sesji. Przyczyna pojedynczego timeoutu nie została ustalona.

## Pozostałe warunki odebrania G2

- Ręczny przebieg przeciągania nagłówków i transferu między dwoma głównymi oknami, w tym anulowanie i zamknięcie celu podczas transferu.
- Próba przejęcia dzierżawy i spóźnionego resize w dwóch głównych oknach. Istniejąca próba właściciela obejmuje ścieżkę pomocniczą.
- Fizyczne przejście między monitorami o różnych DPI, użycie klawiatury i myszy w pełnej sekwencji oraz porównanie końcowych widoków z makietą. Przebieg Headless ma odrębny zakres.
- Katalog hosta zwraca zagregowane dane domen, bez przypisania każdej sesji. Przegląd pokazuje brak przypisania jako brak danych.
