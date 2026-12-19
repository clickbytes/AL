# AL/task/R00-session · IT-0008C · po recenzji walidatora, przed pomiarem

R00 otwarta. Czekamy na dowód CPU, pamięci i ciągłości w tym samym drzewie. R01 jeszcze nie uruchamiać. CURRENT oznacza zgodność wybranych wejść przy odczycie. Historia jest lokalna, bez podpisu.

Po utracie klienta licznik nadal rośnie i nowy klient ma wejście. Po awarii właściciela kill-on-close zakończył procesy. AOT na świeżym Sandbox przeszedł z UTF-8 bez BOM. Cztery naturalne powtórzenia PID odrzuciły wcześniejszy FILETIME. GOV-03 v2 samodzielnie PASS, 3/3 par 44 → 40 bloków po 8 MiB przy dodatkowych 32 MiB rodzica. U=P w 322 obserwacjach. Odmowa 1455 pozostawiła strony zarezerwowane bez przyrostu commit. Historyczne PeakJobMemoryUsed >384 MiB nadal FAIL. Klasa 28 ma lokalną kalibrację, brak gwarancji między systemami. Nie znamy stanu wewnątrz żądania.

Sprawdź offline od katalogu AL. To przeliczenie raportów, nie ponowny pomiar.
- rtk proxy python -B docs/evidence/IT-0008C/review/group.py
- rtk proxy python -B tools/aot-offline/replay.py

Następnie po zakończeniu pełnej macierzy IPC zweryfikuj revised.sha256 (38 wejść po poprawie 5 błędów walidacji, pierwotne inputs.sha256 jest nieaktualne) i procedurę docs/evidence/IT-0008C/combined/reproduce.md. Według plan.md tej próby wymagane błąd przed resume, kontrola i 3 sesje 5% CPU / 384 MiB. Po wymuszonym wyjściu klienta B sprawdzić odmowę, zwolnienie, postęp i ACK klienta C na tych samych uchwytach, następnie stop i pustą grupę. Decyzja po odtworzeniu i recenzji według docs/adr/GOV03.md. CodeGraph NO_INDEX, testy adaptera offline. CG05/06 na AL nieuruchomione. Nowy indeks wymaga decyzji użytkownika.
