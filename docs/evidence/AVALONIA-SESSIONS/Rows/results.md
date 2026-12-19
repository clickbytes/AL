# Dwa rzędy kart · Avalonia na Windows

19.12.2026 · [Zasady interakcji](../../../plans/AVALONIA-SESSIONS.md) · [Poprzednie próby pełnych sesji](../S3/results.md)

## Odbiór

| Sprawdzenie | Wynik |
|---|---|
| [DesktopDpi oraz D1–D4](quick.txt) | Przy 740 × 440 DIP widoczna jedna sesja i trzy dostępne ekrany, skale 100%, 150% i 200%. Przy zerze i jednym ekranie dolny rząd jest ukryty. |
| [Nowa sesja](snapshot.txt) | Karta sesji ma wpisaną nazwę. Kliknięcie karty w innym oknie aktywuje zminimalizowane okno z właściwym terminalem, PID i prawem zapisu. |
| [Podział i ruch](workspace.txt) | Dwa ekrany rozwijają dolny pasek. Po przeniesieniu ekranu oba okna mają po jednym ekranie, bez drugiego paska i ze wspólnym ID sesji. Po powrocie i wznowieniu nadal pięć paneli i cztery terminale. |
| [Pełna próba Windows](summary.json) | 8/8. Preview sprawdza zakończenie terminala z menu pojedynczej karty oraz wymaga potwierdzenia. |
| [WindowRecovery](WindowRecovery.txt) | Przejście przez zmianę rozmiaru, odtworzenie ramki i Ctrl+C. |

[Sesje i katalog](sessions.png) · [Dwa rzędy](two-rows.png) · [Po wznowieniu](restored.png)

## Metoda

Pierwszy [błąd Preview](first-failure.txt) pojawił się po schowaniu karty jedynego ekranu. Próba szukała pozycji zakończenia procesu w niewidocznym pasku. Udostępniono End terminal… w menu aktywnej sesji i skierowano test do widocznej kontrolki. Wcześniejszy host diagnostyczny służył do wstępnej próby. Wynik końcowy dotyczy świeżej paczki.

```powershell
$stage = 'artifacts/AVALONIA-Rows-3d21a559e2f44c20b080b4cd9ced5668'
$report = 'artifacts/AVALONIA-Rows-tests-3d21a559e2f44c20b080b4cd9ced5668'
rtk proxy python -B tools/r02/publish.py $stage --tests
rtk proxy python -B tools/r02/regression.py $stage $report
rtk proxy python -B tests/Integration/WindowRecovery/run.py (Join-Path $stage 'lab')
rtk proxy python -B tools/r02/current_release.py --check $stage
```

Luna przejrzała powiązania kart i założenia prób. Prowadzący wybrał liczenie wszystkich otwartych ekranów okna, aby powiększenie nie usuwało nawigacji. Prowadzący wykonał integrację i próby. To pojedyncza regresja. Nie zamyka macierzy G4 ani próby fizycznych monitorów. Poza zakresem pozostają karty okien z innych procesów AL, wybór jednego z kilku okien tej samej sesji i zamiana całej sesji wewnątrz jednego okna.

Widoczna różnica dotyczy nazw zastępczych. Nienazwane okno zaczyna od Session 1, po wznowieniu katalog wyświetla skrócony identyfikator. Nazwanie sesji w katalogu ujednolica etykietę. W kolejnej iteracji ujednolicić nazwy domyślne i rozdzielić wizualnie karty narzędzi od kart sesji.
