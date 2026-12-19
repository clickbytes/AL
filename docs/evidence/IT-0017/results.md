# IT-0017 · zewnętrzny worker Windows

Nowsza [paczka z próbą wstrzymanego odczytu](pressure.md) przeszła 8/8 prób i rozszerza wyniki opisane niżej.

19 grudnia 2026. Lokalna paczka Native AOT `artifacts/IT-0017-final` przeszła [osiem prób](regression/summary.json) bez pomijania. Inwentarze obejmują [app](app.json) i [lab](lab.json). Osobno opublikowany `ExternalWorkerFixture.exe` jest dostępny w `lab/extensions/fixture`. Desktop i SessionHost z paczki użytkowej działają bez tego fixture.

- Opublikowany host i worker uzgodniły wersję i generację. [Próba procesu](regression/extension-probe/report.txt) potwierdziła brak procesu w stanie Dormant, odmowę bez grantów i po zmianie odcisku, odrzucenie wywołania przez drugiego klienta, sprawdzenie zadeklarowanych operacji i echo 1024 bajtów.
- Awaria oraz przekroczenie czasu zwróciły nieznany wynik i zakończyły proces workera. Kolejne uruchomienia nastąpiły jawnie i otrzymały nowe generacje. Drain został potwierdzony, proces uprzątnięty i stary uchwyt wygasł. Ta sama sesja CMD odpowiedziała przed i po próbie.
- Samodzielna próba protokołu na opublikowanym EXE przeszła uzgadnianie wersji, echo, status, drain, błędne i niepełne ramki oraz awarię. Test Desktop w Release przeszedł. Osobna próba [odzyskiwania okna](window-recovery.txt) potwierdziła Unicode, zmianę rozmiaru, nadrobienie luki, przywrócenie ekranu głównego, Ctrl+C i sprzątanie sesji.
- Pierwsza [próba rozszerzeń](first-extension.txt) ujawniła, że serializacja IPC zamieniała opcjonalną wartość `null` na pusty ciąg bajtów. Kontrakt pomija brakującą wartość podczas serializacji. Test hosta rozróżnia brak danych od poprawnej pustej tablicy i sprawdza kształt rozpoczęcia, wywołania oraz zatrzymania workera.

AOT-02 przeszedł dla tego fixture. EXT-01 i IPC-02 pozostają częściowe. Nadal wymagają pomiaru przy zapełnieniu potoku, testu niezgodnej wersji na granicy host–worker i polityki ponownych uruchomień. Worker jest przypisany do klienta Desktop. Model przypisania do sesji i obserwacja limitów pod równoległym obciążeniem pozostają otwarte. Windows Job ogranicza zasoby i cykl życia, a uruchomiony kod działa z uprawnieniami konta Windows. Rejestr i zgoda dotyczą bieżącego okna. Próba UI wykorzystywała atrapę wyboru folderu. Stan poszczególnych bramek opisuje [plan R07](../../plans/IT-0017-R07.md).

~~~powershell
rtk proxy python -B tools/r02/publish.py artifacts/IT-0017-final --tests
rtk proxy python -B tools/r02/regression.py artifacts/IT-0017-final "$env:TEMP/AL-regression-IT-0017-final"
rtk proxy python -B tests/Integration/ExternalWorkerFixture/protocol_smoke.py artifacts/IT-0017-final/lab/extensions/fixture/ExternalWorkerFixture.exe
rtk proxy python -B tests/Integration/WindowRecovery/run.py artifacts/IT-0017-final/lab
~~~

Publikacja i runner wymagają nowych ścieżek dla kolejnego przebiegu.
