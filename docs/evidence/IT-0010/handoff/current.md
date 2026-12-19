# AL · IT-0010 · R01 w toku

R00 przyjęte dla badanego Windows x64. GOV-03 v2 przeszło 3/3 odmów, historyczny próg szczytu FAIL 3/3. Osobna próba ConPTY przez 1800 s potwierdziła 31 wizyt i 62 migawki. Po 15 wymuszonych wyjściach klienta odzyskano ekran mimo luk w historii. Utrata właściciela kończy drzewo.

Czytaj docs/evidence/IT-0010/results.md i docs/adr/R01.md. Broker b4 obsługuje status i pomiary dwóch modułów, bez PTY. Managed i Native AOT. Świeży Windows Sandbox, 47 par lokalnych, 54 odpowiedzi wyścigów, 12 wyjść. Z katalogu AL sprawdź offline `rtk proxy python -B tools/r01/audit.py` i `rtk proxy python -B docs/evidence/IT-0008C/review/combined-final.py`. Budowa w src/AL.Runtime/README.md.

Następne zadanie IPC-01. 16 niekompletnych pomiarów nie blokuje osobnego statusu. Przy 16 + 4 status niedostępny, po około 4 s oba adresy wracają w tej samej generacji. Sprawdź kolejne fale oraz rozróżnienie przeciążenia i braku właściciela. IPC-02 wymaga testu odebrania praw po autoryzacji i podczas ponownego łączenia. Nie przechodź jeszcze do R02.

SoftwareGraph ma 72 testy i wersjonowane rezerwacje. Dwa zadania mogą zmieniać ten sam plik. Rozdziel zakres zapisu i sprawdź wyniki. SG06 otwarte, SG07 czeka. CodeGraph NO_INDEX, brak punktacji. Utworzenie indeksu wymaga decyzji użytkownika. Nie zmieniaj START.MD ani ENTAGLE.
