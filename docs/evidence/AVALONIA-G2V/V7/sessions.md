# V7.C · terminale i odtwarzanie

[Wynik](results.md) · [Powtórzenia](repeat.txt) · [Model docelowy](../../../plans/AVALONIA-SESSIONS.md)

- [Workspace](workspace.txt) potwierdził cztery panele, procesy 24184 i 37424, dwóch obserwatorów, epokę 3, izolację wejścia, zamianę miejsc, przeniesienie i odłączenie. Osobna próba głównego okna używała PID 19612 i 2276.
- [Snapshot](snapshot.txt) potwierdził zapisy nazwane i automatyczne, obserwację, wybór zapisu oraz PID 25988 i 37500. Po wymianie właściciela odtworzono sam układ. Uruchomienie profilu wymagało jawnej akcji.
- [WindowRecovery](WindowRecovery.txt) potwierdził zgodność pozycji obserwatora i renderera po luce, powrót do głównego bufora i świeże wyjście po Ctrl+C.
- Pierwsze niepowodzenie preview i zmiana warunku oczekiwania są opisane w [raporcie](results.md). Wymuszone niepowodzenie drugiego okna i opóźnienie dodatkowego podłączenia pozostają otwarte.

PID-y dotyczą wyłącznie konkretnej próby. Tożsamość terminala wyznacza para generacji właściciela i ID. Testy osobnych procesów nie dowodzą obsługi katalogu wielu pełnych sesji.
