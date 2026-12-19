# G2V · Windows Native AOT · V0–V3

19 grudnia 2026 · [Plan wykonawczy](../../plans/AVALONIA-G2V.md) · [Poprzedni odbiór G2](../AVALONIA-G2/results.md)

## Obrazy i obserwacje

- [Pierwszy start](first-run.png) i [jedna sesja](focused.png) mają rozmiar 1920 × 1050. W [makiecie Carbon](../AVALONIA-G1/mockup-focused-1920.png) i sesji natywnej w kolumnie x=600 pasek tytułu zajmuje 28 px, nagłówek panelu 24 px, a stopka z separatorem 25 px. Tło terminala od y=52 ma kolor #15191F. Dolna linia nagłówka ma #384554 w aplikacji i #333D4A w JS.
- [Dwa panele](split.png) przy 1040 × 680 mają osobne nagłówki. Wąski pasek pokazuje ikonę wyszukiwania. Oba panele noszą nazwę PowerShell 7, a PID celu wejścia jest widoczny w stopce. Warto sprawdzić rozróżnianie takich sesji podczas pracy z klawiaturą.
- Treść powłoki zależy od prawdziwego procesu. Etykieta projektu, pomiary CPU i Ask AL z makiety wymagają podłączenia odpowiednich danych lub funkcji. Stopka pokazuje Terminal i Commands.

## Weryfikacja

[Regresja](summary.json) objęła 8 scenariuszy, w tym [panele i izolację wejścia](workspace-probe.txt). [WindowRecovery](WindowRecovery.txt) sprawdził m.in. utratę fragmentu strumienia, odbudowę ekranu i powrót do powłoki. Oba skrypty startowe w trybie -BuildOnly wskazały app/AL.Desktop.exe z paczki z raportu. Testy Desktop, 9 testów narzędzi r02 i 6 testów makiety przeszły. Symulacja DPI obejmowała 100%, 150% i 200%. Przejścia między fizycznymi monitorami i ręczne przejmowanie kontroli między oknami pozostają otwarte.

## Wznowienie

V4 obejmuje paletę, Commands i Find. Zacznij od testu zamykania Escape i kierowania klawiszy po zmianie aktywnego panelu. Porównaj rozmiar PTY przed otwarciem i po zamknięciu. Następnie przejdź do V5 i V6 według planu.
