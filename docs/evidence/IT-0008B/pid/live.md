# GOV-02 · test z żywym uchwytem

[Plan](plan.md) spełniony w [serii pair-03](../ipc/pair-03.log). Cztery naturalne powtórzenia numerów procesu w 54 prawidłowych uruchomieniach. Zestawienie [live.json](live.json) wiąże PID 15112, 20608, 14232 i 22068 z czterema istniejącymi raportami o zakończeniu procesów i nowymi obserwacjami. Sam odczyt starych zapisów nie wystarcza do tego testu.

Przed wznowieniem nowego procesu ten sam uchwyt przechodził przez ProcessLease.TryOperate. Przy każdym trafieniu odrzucono operację ze starym FILETIME bez wykonania odczytu. Następnie zaakceptowano bieżącą parę i odczytano nową tożsamość. W pozostałych 50 przypadkach nie było starszej pary w historii. Nie otwierano procesów według historycznego PID. Wszyscy właściciele zakończyli TUI kodem 79 przy zerowej liczbie aktywnych procesów po stop.

Odtworzenie w katalogu AL sprawdza aktualne skróty, źródła historii i wcześniejszą parę dla każdego żywego uchwytu. Druga kontrola sprawdza sesje, w tym zamknięcie. Losowy przydział kolejnych PID przez Windows może dać inną liczbę trafień.

```powershell
rtk proxy python -B spikes/AL.PidHistory/verify_live.py docs/evidence/IT-0008B/ipc/pair-03
rtk proxy python -B spikes/AL.LiveIpcProbe/compare.py docs/evidence/IT-0008B/ipc/pair-03
```

Zakres to kontrolowana operacja odczytu na utrzymywanym uchwycie procesu. Nie stanowi próby odzyskania uchwytu po restarcie właściciela ani przeniesienia tożsamości między hostami.
