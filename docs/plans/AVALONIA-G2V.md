# G2V · przeniesienie wyglądu makiety do Avalonia

[Zakres funkcjonalny G2](AVALONIA-G2.md) · [Makieta](../mockups/index.html) · [Odbiór Windows](../VALIDATION.md)

Wzorzec Carbon dla [pierwszego startu](../evidence/AVALONIA-G1/mockup-first-run-1920.png) i [jednej sesji](../evidence/AVALONIA-G1/mockup-focused-1920.png) ma 1920 × 1050. Uwzględnij też dwie sesje w oknie 1040 × 680. Pasek demonstracyjny JS pozostaje narzędziem makiety. Źródła UI znajdują się w głównym `src/AL.Desktop/`. W repozytorium jest również zagnieżdżona kopia AL.

| Etap | Właściciel zmian i granice | Sprawdzenie |
|---|---|---|
| V0 | Launcher. `run.ps1`, `tools/r02/current_release.py`, lista katalogów w `publish.py`. Wybór paczki z aktualnymi wejściami i zgodnym manifestem aplikacji. | Sprawdź `-BuildOnly` przez PowerShell i Git Bash. Zmienione źródła lub uszkodzenie pliku paczki dyskwalifikują wpis pamięci podręcznej. |
| V1–V2 | Rama. `WorkspaceStyle.cs` i `TerminalWindow.Chrome.cs`. Ikony 14 DIP, pasek 28 DIP, nazwy automatyzacji. Prowadzący składa karty i start w `TerminalWindow.Layout.cs`. | `tests/Integration/DesktopDpi`, trzy dostępne karty i polecenia przy 740 × 440 DIP, 100/150/200%. |
| V3 | Panele. `PaneHeader.cs`, `TerminalWindow.Panes.cs`, `WorkspacePaneView.cs`. Prowadzący integruje `TerminalGrid.cs`, `TerminalPainter.cs`, pasek celu wejścia i próby. | Nagłówek 24 DIP również przy jednej sesji, rozróżnienie piszącego i obserwatora, dwa PID-y, zaznaczenie i wejście. Jawne kolory VT zachowują RGB. |
| V4 | Polecenia. `CommandPalette.cs`, `CommandsPanel.cs`, `TerminalSearchPanel.cs` i `TerminalWindow.Alc.cs`. Wzorzec `js/views/composer.js`, `js/views/commands.js`, `css/composer.css` pod `docs/mockups/`. Korzystaj z istniejących trybów w `TerminalWindow.InputBar.cs` oraz `ActiveController` i `ActiveTerminal`. | Przechwyć obrazy palety, Commands i Find. Sprawdź Escape, zmianę celu po podglądzie, brak dodatkowego wejścia i identyczną geometrię PTY przed otwarciem oraz po zamknięciu. |
| V5 | Boczne panele. `SessionOverviewView.cs`, `TerminalWindow.Overview.cs`, `ResourceInspector.cs`. Wzorzec `js/views/sidebar.js`, `js/views/inspector.js` i `css/shell.css`. Inspektor dokowany po prawej, 232 DIP. Sesje po lewej, 216 DIP. Prowadzący zajmuje się kompozycją w `TerminalWindow.Layout.cs`. | Odczyty spóźnione po zmianie sesji odrzucone. Uprawnienia potwierdzone po zmianie writera. Brak przypisania domeny lub pomiaru oznaczony jawnie. |
| V6 | Nawigacja. `TerminalWindow.Settings.cs` i `WorkspaceSnapshotDialog.cs` oraz nowe kontrolki widoków zgodne z `js/views/settings.js`, `js/views/layouts.js`. Osobne zadania dla funkcji dialogu i kompozycji workspace. | Zmiana widoku zachowuje działające powłoki, zaznaczenie, zatwierdzone preferencje i zapamiętany fokus. |
| V7 | Prowadzący. Przegląd kontaktu z klawiaturą i myszą, porównanie obrazów, pełny przebieg z `--tests` i WindowRecovery. | Raporty obejmują wersję paczki i osobne wyniki testów ręcznych i automatycznych. |

## Kolejka V4–V7

[Graf zależności i przydziały per plik](AVALONIA-G2V-V4-V7.md) rozwija powyższą tabelę. Zacznij od V4.0 i przekaż każdemu wykonawcy wspólny kontekst oraz jego sekcję.

## Zasady przekazania

Każdy wykonawca otrzymuje swój wiersz, aktualny plik referencyjny, listę właścicieli, interfejsy od prowadzącego i informację o próbach, które już przeszły. Przed pracą używa `rtk proxy codegraph status` i jednego celowanego `codegraph explore` z nazwą kontrolki i jej właściciela. Zwraca ścieżki zmian, wyniki, ograniczenia i instrukcję wpięcia. Prowadzący wykonuje osobny przegląd i wspólną publikację.

Szybkie próby z katalogu AL to `rtk proxy dotnet run --project tests/Unit/AL.Desktop.Tests -c Release -p:RestoreLockedMode=true` i analogicznie `tests/Integration/DesktopDpi`. Pełna procedura jest w [VALIDATION.md](../VALIDATION.md). Wersję do porównania identyfikuje manifest wejść. Zapisuj obrazy z faktycznej paczki. Po każdej zmianie wyglądu porównaj nagłówki, marginesy, dostęp do akcji i cel wejścia niezależnie od wyniku regresji funkcjonalnej.
