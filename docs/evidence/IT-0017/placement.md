# R07 · worker powiązany z sesją

19 grudnia 2026. Worker `per-session` jest przypisany do identyfikatora terminala, uwierzytelnionego klienta, epoki bieżących uprawnień do pisania i oddzielnej generacji workera. Operacje sprawdzają to powiązanie pod blokadą sesji. Zmiana piszącego, odłączenie piszącego albo zakończenie sesji zamyka przypisany proces. `shared-worker` nadal ma zakres klienta. Oba umiejscowienia korzystają ze wspólnego limitu czterech workerów.

W Desktopie pakiet `per-session` wymaga aktywnej karty z prawem zapisu. Okno akceptacji pokazuje docelową sesję. Zmiana karty blokuje wywołania na wcześniejszym powiązaniu i pozostawia możliwość zatrzymania workera w pierwotnej sesji, jeśli uprawnienie nadal obowiązuje. Powrót do pracy w innym celu wymaga jawnego zatwierdzenia. Dialog Avalonia Headless sprawdzono przy użyciu atrapy usługi.

Test hosta Release potwierdził odrzucanie obserwatora i nieaktualnej epoki, serializację wywołania ze zmianą piszącego, kolejność sprzątania i niezależną pracę innej sesji. Testy Desktop Release potwierdziły sprawdzanie połączenia, sesji, epoki i aktywacji karty.

## Wyniki paczki

`artifacts/IT-0017-placement-detached` przeszła [8 z 8 prób Windows Native AOT](placement/regression/summary.json). Osobny [test odzyskiwania okna](placement/window-recovery.txt) przeszedł na tej samej paczce. Zachowano inwentarze [app](placement/app.json), [lab](placement/lab.json) oraz [źródeł paczki](placement/inputs.json).

[Próba rozszerzeń](placement/regression/extension-probe/report.txt) potwierdziła odmowy dla obserwatora, innej sesji i cudzego zakresu. Przejęcie prawa pisania zachowało powłokę i zakończyło jej dotychczasowy worker. Nowy piszący dostał nową generację. Zamknięcie wybranej sesji zakończyło jej powłokę i worker. Druga sesja z własnym workerem oraz worker współdzielony pozostały aktywne. Gdy testowa powłoka zakończyła się podczas opóźnionego handshake, host zarejestrował ukończenie startu i następnie uprzątnął worker. Sesja niezależna wciąż odpowiedziała.

W obu umiejscowieniach odczyt Windows Job wykazał twardy limit CPU 200 punktów bazowych, 64 MiB i jeden proces. Okresy obciążenia nakładały się przez 968 ms. Oba workery zwiększyły licznik CPU, odrzuciły alokację 72 MiB oraz uruchomienie drugiego EXE. W każdym Job lista zawierała wyłącznie badany proces. Próba odczytuje nałożony limit CPU i przyrost licznika. Ocena przepustowości długotrwałego obciążenia CPU pozostaje otwarta.

Oddzielny provider tworzący własną sesję przez rozszerzenie i negocjowanie kontraktów rzeczywistego wznowienia pozostają do wdrożenia. Sprawdzony worker `per-session` jest przypinany do istniejącej sesji terminalowej.

## Pomiar poprzedzający publikację

Pierwsza próba budżetu odczytała limit jednego procesu, a lista Windows Job pokazała w nim EXE workera i dodatkowy `conhost`. Pomiar po zastąpieniu `CREATE_NO_WINDOW` przez `DETACHED_PROCESS` pokazał tylko worker. Nadal działały oba przekierowane potoki, Windows odrzucił uruchomienie drugiego EXE, a zadeklarowany limit pamięci spowodował odmowę alokacji ponad 64 MiB. [Flagi tworzenia procesu Windows](https://learn.microsoft.com/en-us/windows/win32/procthread/process-creation-flags) · [Odczyt konfiguracji i stanu Windows Job](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-queryinformationjobobject)
