# V7 · odbiór Avalonia na Windows

19.12.2026 · Native AOT · `0c8b25ec5ead451bba81c0f55c0778ff` · [Plan i komendy D1–D4 oraz R](../../../plans/AVALONIA-G2V-V4-V7.md)

**Automatyczna regresja Windows zaliczona. Odbiór sprzętowy częściowy.** [Wynik 8/8](summary.json) obejmuje self-test, probe, preview, vim-probe, workspace-probe, snapshot-probe, cli-probe i extension-probe. [Drugi pełny przebieg](recheck.json) dał 8/8 w osobnym katalogu z nowymi identyfikatorami uruchomień. Weryfikacja objęła 20 plików app i 33 lab. [WindowRecovery](WindowRecovery.txt) sprawdził zmianę rozmiaru, przerwę w odbiorze, powrót z bufora alternatywnego i Ctrl+C. Oba skrypty run w trybie -BuildOnly wskazały ten sam program po sprawdzeniu aktualności paczki.

[Pomiary](visual.md) · [Interakcja](interaction.md) · [Terminale i odtworzenie](sessions.md)

## Wygląd i sterowanie

[Porównaj 12 par JS i Avalonia](compare.html) · [Rozmiary i SHA-256](pairs.json) · [Inspektor obserwatora](observer.png) · [Odmowa w Commands](commands-denied.png)

Porównanie używa motywu Carbon, obrazów 1920 × 1050 i 1040 × 680. Suwak odsłania tę samą część obu obrazów. Rozdzielczości i sumy kontrolne sprawdzono dla wszystkich 24 plików. Zawartość powłoki i odczyty zależą od działającego hosta. Zgodność wymiarów nie przesądza o zgodności wyglądu.

[Testy D1–D4 i narzędzi](quick.txt) obejmują m.in. odpowiedzi zasobów w odwrotnej kolejności, odświeżenie po zapisie, zmianę właściciela, zamknięcie i wyjście obserwowanego terminala. Próby DesktopDpi korzystają z symulowanych kliknięć i skal 100%, 150% oraz 200% dla ośmiu motywów. Scenariusze narzędzi obejmują powrót przez Escape, przełączanie kart i ponowne pisanie. Szczegóły wcześniejszych przebiegów zawierają [V4](../V4/results.md), [V5](../V5/results.md) i [V6](../V6/results.md).

## Przejęcie i odtworzenie

Pierwszy przebieg V7 a40c9b0c dał 7/8. Preview próbował przejąć wejście przed potwierdzeniem odłączenia drugiego właściciela. Po poprawce próba sprawdza PID i epokę prawa do wejścia względem stanu początkowego. Oczekuje zwolnienia (+2), potem potwierdza przejęcie (+3). [Cztery dodatkowe przebiegi](repeat.txt) preview i workspace-probe przeszły na tej samej paczce. Powtórzenie używa tools/r02/regression.py z osobnym folderem wyniku i --omit dla sześciu pozostałych prób.

[Układ 2 × 2](workspace.txt) zawiera dwa terminale i dwa dodatkowe widoki obserwatorów. [Odtworzenie](snapshot.txt) potwierdza żywe PID-y, układ po utracie właściciela i jawny start profilu. Pole sessions w raportach zlicza sesje terminalowe hosta. [Pełna sesja użytkownika](../../../plans/AVALONIA-SESSIONS.md) to kolejny etap.

## Otwarte próby i różnice

- Sprawdzić fizyczną mysz, fokus i przenoszenie okna między monitorami z różnym DPI. Osobno wymusić błąd otwarcia drugiego okna i opóźnienie połączenia dodatkowego widoku.
- Settings udostępnia motywy i dostępne preferencje. Brakuje pełnych ustawień per profil. Layouts wymaga API usuwania zapisu.
- Resources pokazuje bieżące dane hosta i limit terminala. Globalne budżety, domeny i historia wymagają odrębnej implementacji.
- Wynik dotyczy Windows. Nie obejmuje innych platform ani decyzji o publikacji.
