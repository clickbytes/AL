**AL/task/R00-session · IT-0008C** — wracamy do `3f08a42a002e`, poprzednia wersja `b7eddee16ba7`. CURRENT potwierdza zgodność wybranych wejść przy odczycie. Historia jest lokalna, bez podpisu.

**R00 pozostaje otwarta. R01 jeszcze nie uruchamiać.** Brakuje wspólnego dowodu CPU, pamięci i ciągłości w tym samym drzewie procesów.

Po utracie klienta licznik rośnie, a nowy klient ma wejście. Po awarii właściciela kill-on-close zakończył procesy. AOT przeszedł na świeżym Sandbox z UTF-8 bez BOM. Cztery powtórzenia PID odrzuciły wcześniejszy FILETIME.

GOV-03 v2 samodzielnie PASS. W 3/3 par dodatkowe 32 MiB rodzica zmniejszyły liczbę bloków po 8 MiB z 44 do 40. U=P w 322 obserwacjach. Odmowa 1455 pozostawiła rezerwację bez wzrostu commit. Historyczne PeakJobMemoryUsed >384 MiB nadal FAIL. Klasa 28 ma lokalną kalibrację. Stan wewnątrz żądania pozostaje nieznany.

Obie kontrole offline przeszły. Przeliczono raporty bez ponownego pomiaru. CodeGraph NO_INDEX, adapter testowany offline, CG05/06 na AL nieuruchomione. Indeks wymaga decyzji użytkownika.

Po pełnej macierzy IPC sprawdzić `inputs.sha256` i `docs/evidence/IT-0008C/combined/reproduce.md`. Plan obejmuje błąd przed resume, kontrolę i trzy sesje 5% CPU / 384 MiB. Po wymuszonym wyjściu B sprawdzić odmowę, zwolnienie, postęp i ACK klienta C na tych samych uchwytach, następnie stop i pustą grupę. Decyzja po odtworzeniu i recenzji według `docs/adr/GOV03.md`.
