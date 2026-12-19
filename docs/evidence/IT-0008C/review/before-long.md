# Recenzja przed długą próbą SESS-01

**Metoda nadaje się do długiej próby na tym hoście.** Recenzja offline, bez uruchamiania programów .NET. Nie rozstrzyga jeszcze wyniku długiej sesji.

## CombinedCommitProbe

Wszystkie [pięć kontrprzykładów](combined-plan.md) ponownie zastosowałem do oddzielnych kopii test_offline.joined(). Każdy zatrzymał ocenę wyjątkiem ValueError. accounting.py wykrył U poniżej badanego commit, regresję szczytu i zdarzenie przed odczytem portu. continuity.py wykrył okno krótsze niż pomiar CPU. audit.py odrzucił sprzeczny stan po błędzie startu. Wszystkie 10 testów offline przeszło. Odczyty U i P są sekwencyjne. Ich rozbieżność pozostawia wynik nierozstrzygnięty, co chroni przed pochopną akceptacją.

## DetachProbe

[Pilot](../detach/pilot-01/trace.jsonl) potwierdza pięć odrzuceń i trzy wizyty w tej samej sesji. Właściciel sprawdza żywe uchwyty, czasy utworzenia i członkostwo. Oba końce rury sprawdzają PID partnera. Po wyjściach 0, −1, 0 licznik wzrósł odpowiednio 5→6, 29→30 i 342→343. Wszystkie 343 znaczniki w nagraniu są kolejne. Obie tożsamości drzewa zakończone kodem 79, grupa pusta.

Po awarii B klient C w sekundzie 42,001 wrócił od potwierdzonego offsetu A = 231. Przy pozycji 9660 najstarszy dostępny bajt miał offset 1468. Luka 1237 B jest poprawna, delta pusta, na ekranie licznik 341. Odpowiedź na c pojawiła się do offsetu 9708. Pełne nagranie ma 9737 B. To dowód odtworzenia widoku pomimo luki w historii.

Niezależnie przeliczyłem wszystkie sześć widoków z surowych bajtów ASCII od AL-CHILD do offsetów 210, 231, 903, 923, 9660 i 9708. Podział przez LF, powrót kursora przy CR, ostatnie 24 wiersze uzupełnione do 90 kolumn i historia ograniczona do 100 dały pełną zgodność tekstu, X, Y i długości historii. Dwa offsety kończą się między CR i LF. [Zapis replay](../detach/pilot-01.log) raportuje trzy rozmiary porcji. Sam verify.py nie odtwarza całej siatki.

## Przed interpretacją długiej próby

- Schedule.Run pobiera licznik przez WaitPast, później osobno odczytuje Length po kolejnej kontroli i Refresh. Nowa porcja między nimi może spowodować fałszywe odrzucenie poprawnego zapisu. Dla przyszłego wariantu pobierać tick i offset pod jedną blokadą. W tej serii zachować rygorystyczne porównanie. AtExit jest odczytem po wyjściu, bez osobnego offsetu granicy. Postęp jest obserwowany po stronie właściciela, możliwe są bajty w drodze.
- Awaria zachodzi po zastosowaniu odpowiedzi, powrót wykorzystuje ostatni prawidłowo zachowany kursor. Pilot ani plan 31 wizyt nie badają przerwania w trakcie niezakończonego wejścia. 1800 s to czas działania sesji z okresowymi wizytami. Najdłuższe planowane odstępy między startami wizyt to 110 s.
- Owner.Run pobiera job.Settings() przed jawnym stop w finally. Wyjątek diagnostyki lub watchdog może pozostawić wyłącznie ochronę kill-on-close. Przy braku potwierdzonego stop wynik pozostaje niezaliczony. W przyszłości oddzielić awarię diagnostyki od próby jawnego stop. Zachować log replay również dla długiej próby, bo end.json powstaje wcześniej.

Sprawdzenia z katalogu AL

```powershell
rtk proxy python -B spikes/AL.CombinedCommitProbe/test_offline.py -v
rtk proxy python -B spikes/AL.DetachProbe/verify.py docs/evidence/IT-0008C/detach/pilot-01
```
