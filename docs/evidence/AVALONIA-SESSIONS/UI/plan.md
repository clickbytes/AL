# Spójność interfejsu Avalonia · 19.12.2026

[Wyniki i porównania](results.md) · [model sesji](../../../plans/AVALONIA-SESSIONS.md) · [punkt odniesienia](../Rows/results.md)

```mermaid
flowchart TD
  A["UI-00 · Zrzuty Rows i makieta V7"] --> B["UI-01/02 · Style wspólne"]
  B --> C["UI-03 · Karty i rama"]
  C --> D["UI-04 · Nawigacja i katalog"]
  C --> E["UI-05 · Nagłówki paneli"]
  D --> F["UI-06/07 · Skróty, status i polecenia"]
  E --> F
  B --> G["UI-08 · Ustawienia"]
  B --> H["UI-09 · Inspector i Resources"]
  F --> I["UI-10 · Dialogi i puste widoki"]
  G --> I
  H --> I
  I --> J["UI-11 · Klawiatura i wskaźnik"]
  J --> K["UI-12 · DPI, paczka, odtworzenie i przegląd zrzutów"]
```

## Podział pracy i punkty kontrolne

Pliki bez ścieżki są w `src/AL.Desktop`. Każdy wiersz opisuje zakres tej serii zmian. Pełna zgodność pikselowa z makietą pozostaje poza tym odbiorem.

| Etap i odpowiedzialność | Miejsce i kryterium sprawdzenia |
|---|---|
| 00 · prowadzący | Porównać okna [Rows](../Rows/results.md) oraz widoki [V7](../../AVALONIA-G2V/V7/). Porównywać te same funkcje przy tej samej wielkości okna. |
| 01–02 · Luna | `WorkspaceStyle.OutlineAction`, `SectionHeading`. Wspólne nagłówki sekcji i obramowania akcji z kolorami aktywnego motywu. Sprawdzić również jasny motyw. |
| 03 · Sol | `TerminalWindow.SessionTabs`, `.Chrome`, `.Layout`. Pierwszy rząd grupuje sesje i narzędzia. Drugi pojawia się przy co najmniej dwóch ekranach. Aktywny ekran i liczba paneli mają być widoczne również po wznowieniu. |
| 04 · prowadzący | `SessionOverviewView.UpdateScreens`, `TerminalWindow.Overview`, `WorkspaceCatalogView`, `WorkspaceThumbnail`. Sprawdzić bieżącą nazwę, przejście do ekranu i osobną listę procesów. W `src/AL.Workspaces/WorkspaceCatalogStore.cs` nazwa początkowa obowiązuje tylko przy tworzeniu wpisu. Zapis po zmianie nazwy nie może jej nadpisać. |
| 05 · prowadzący | `PaneHeader`, `TerminalPainter`. Przy zwężeniu część akcji trafia do menu. Obserwator oczekujący na ramkę nie powinien dostać propozycji uruchomienia PowerShell. |
| 06–07 · Sol i prowadzący | `TerminalWindow.Commands`, `CommandPalette`, `CommandsPanel`, `TerminalWindow.InputBar`. Ctrl+Shift+W zamyka narzędzie lub odłącza ekran. New screen i Open profile są rozróżnialne, a stare hasła wyszukiwania nadal działają. |
| 08 · Luna | `SettingsView`, `TerminalWindow.Settings`. Ograniczona szerokość treści, osiem próbek, odrębne zastosowanie motywu w oknie i zapis dla nowych okien. |
| 09 · Resources | `ResourceFormatting`, `SessionInspectorView`, `ResourcesView`, `ResourceInspector`. Wspólne jednostki i brak danych. Paski pokazują rezerwacje miejsc. Obserwator nie może zmieniać limitu CPU. |
| 10 · Luna, Sol i prowadzący | `WorkspaceSnapshotDialog`, `TerminalWindow.ConfirmAsync`, `.Layout`. Potwierdzenie End terminal wskazuje PID. Browse sessions otwiera katalog bez dodatkowego kroku. |
| 11 · prowadzący | `tests/Integration/DesktopDpi/Program.cs`, `PreviewProbe`, `ToolNavigationProbe`. Sprawdzić Escape, zmianę narzędzi, dostęp do ostatniego ekranu i zachowanie przy szerokościach 1099, 1100 i 1101 DIP. |
| 12 · prowadzący | [Procedura D1–D4 i Windows](../../../plans/AVALONIA-G2V-V4-V7.md). Sprawdzić paczkę Native AOT, mapy PID, WindowRecovery, zrzuty, uruchomienie z obu skryptów i aktualność SoftwareGraph. |
