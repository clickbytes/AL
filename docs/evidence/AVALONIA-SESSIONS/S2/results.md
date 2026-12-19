# Pełne sesje · S2 i pierwszy przebieg S3

19.12.2026 · Windows x64 · Native AOT · `artifacts/AVALONIA-S2-3d1c5c10ff8c4f059c3e5aadc9f744dd`

[Plan i polecenia](../../../plans/AVALONIA-SESSIONS-S0-S4.md) · [Przebieg prac](checkpoints.md) · [D1–D4](quick.txt) · [Windows 8/8](summary.json) · [WindowRecovery](WindowRecovery.txt)

## Próba

L uruchomił D1–D4, testy JS i Pythona według V7, a następnie poniższy zestaw. Numery PID i generacje w raportach dotyczą osobnych izolowanych hostów. W każdym przebiegu należy podstawić nowy identyfikator katalogu.

```powershell
$stage = 'artifacts/AVALONIA-S2-3d1c5c10ff8c4f059c3e5aadc9f744dd'
$report = 'artifacts/AVALONIA-S2-tests-3d1c5c10ff8c4f059c3e5aadc9f744dd'
rtk proxy python -B tools/r02/publish.py $stage --tests
rtk proxy python -B tools/r02/regression.py $stage $report
rtk proxy python -B tests/Integration/WindowRecovery/run.py (Join-Path $stage 'lab')
rtk proxy python -B tools/r02/current_release.py --check $stage
```

## Wyniki

- D1–D4, 6 testów makiety i 9 testów narzędzi przeszły. Pełne R 8/8, WindowRecovery i zgodność wejść paczki potwierdzono przed dalszymi zmianami.
- [P3 na żywo](workspace.txt) · [pięć paneli](full-session.png) · [powrót z drugiego okna](returned.png). Dwa ekrany, pięć paneli, cztery terminale. Dwa widoki logów mają tę samą parę generacja i ID. Znaczniki build i runner pozostają rozdzielone. Powiększenie, ruch tam i z powrotem zachowują układ 60/40, identyfikator ekranu i aktywny panel. Widok przeniesiony obserwuje. W tym scenariuszu runner jest po lewej. Wąski obserwator może przyciąć długi wiersz.
- [Katalog](sessions.png) · [P2, P3 i P4](snapshot.txt). Katalog otwiera B, zachowuje wcześniejszą historię i przy powtórzeniu nadaje fokus istniejącemu panelowi. Zamknięcie przed upływem dwóch sekund zapisuje ostatnią zmianę. Przygotowanie okien poprzedza dołączenie obserwatorów. Odrębny test P3 odtwarza zbudowaną na potrzeby testu migawkę, sprawdza klucze, PID, aktywny panel i proporcje. Po zmianie generacji P4 ma pięć przerwanych paneli i zero procesów. Jawny start daje jeden nowy cmd i cztery przerwane panele.
- Pierwsze R miało 6/8. Zastąpiono zbyt wczesny odczyt stanu palety i katalogu oczekiwaniem na konkretne kontrolki. Weryfikacja etapowa s2check1–4, potem świeże pełne R powyżej.
- Autorzy L, Luna i Sol. Luna osobno sprawdziła ruch ekranów i fokus, L sprawdził integrację oraz obrazy. Recenzja nie pokrywa równoczesnych ruchów do istniejących okien.

## Dalszy odbiór

G2 i G3 pozostają częściowe. Brakuje wspólnej ścieżki od interaktywnego utworzenia P3 do Resume, niezależnego licznika wywołań startu i pełnej próby awarii per panel. Próba z menu, tworzenie sesji i potwierdzenie ostatniego ekranu są w następnym przebiegu. Fizyczne przeciąganie, F11 i migracja między monitorami pozostają do sprawdzenia.
