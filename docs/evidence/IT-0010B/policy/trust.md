# IT-0010B · P1 · Granica zaufania

Stan odniesienia to b4 z [IT-0010](../../IT-0010/results.md). Odczyt kodu Endpoint, BrokerServer, BrokerSession i LocalClient pokazuje kontrolę procesu przy połączeniu, ograniczenie pomiarów do kanału danych i sprawdzenie generacji przed wysłaniem pomiaru do kolejki. Po pobraniu z kolejki dyspozytor sprawdza anulowanie i wywołuje handler. b4 nie przechowuje wersji nadania i nie oferuje cofnięcia uprawnień. Zmiana praw w kolejce ani reconnect po cofnięciu nie są wykonalnymi przypadkami bazowego API. Istniejące dane o odmowach pochodzą z b4.

| Klient i wersja | Status | Pomiar na kanale danych | Pomiar na kanale statusu |
|---|---|---|---|
| Proces niespełniający kontroli endpointu | Odmowa | Odmowa | Odmowa |
| Rozpoznany proces z aktualnym nadaniem statusu i pomiaru | Tak | Tak | Odmowa |
| Rozpoznany proces z nadaniem tylko statusu | Tak | Odmowa | Odmowa |
| Rozpoznany proces po cofnięciu nadania, również po reconnect | Odmowa | Odmowa | Odmowa |
| Żądanie przyjęte przed zmianą nadania, sprawdzone po zmianie | Odmowa dla starej wersji | Odmowa dla starej wersji | Odmowa |
| Nowe żądanie po jawnym nadaniu tylko pomiaru | Odmowa | Tak | Odmowa |
| Żądanie przypięte do innej generacji brokera | Odmowa | Odmowa | Odmowa |

Źródłem tożsamości jest systemowy uchwyt pipe. W b4 endpoint łączy ograniczenie do bieżącego użytkownika z PID zwróconym przez OS, sprawdzeniem sesji i ścieżki obrazu żywego procesu. Rozróżnienie instancji procesu wymaga też czasu jego uruchomienia. JSON nie ustanawia tożsamości ani nadania. Jawnie podana generacja może tylko zawęzić oczekiwanego właściciela.

Ścieżka obrazu pozwala porównać położenie hosta. Osobny manifest b4 wiąże skróty EXE oraz bibliotek publikacji managed. Wynik endpointu nie dowodzi integralności bibliotek ani odporności na podmiany plików przez tego samego użytkownika.

Wersja nadania i generacja brokera pochodzą z polityki serwera. Kontrola przy przyjęciu wiąże pracę z nadaniem. Kontrola u dyspozytora musi rozstrzygać dostęp przed startem handlera, również po jawnym ponownym nadaniu. Cofnięcie przed startem wyklucza skutek. Handler rozpoczęty przed cofnięciem zachowuje swoją semantykę zakończenia.
