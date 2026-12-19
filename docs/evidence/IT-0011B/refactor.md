# IT-0011B · Przeniesienie projektów i sterowanie sesjami

19 grudnia 2026, Windows x64, SDK 10.0.403. [Wyniki maszynowe i tożsamości procesów](refactor.json) · [ADR R02](../../adr/R02.md) · [Procedura](../../../tools/r02/README.md).

## Zakres i kolejność

1. W starym drzewie AL.Runtime obsługiwał Grid i Display. Desktop i SessionHost używały własnego protokołu. Przeniesienie projektu zmieniało ścieżki w metadanych hosta. Dostawca kontraktów to ModuleApps 0.3.0, commit `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`. Publikator sprawdza siedem plików wejściowych przed budowaniem w odizolowanym katalogu.
2. Wprowadziliśmy sześć żądań sterujących w kontraktach sesji, typowanych klientów w Session.Client i statyczne handlery w SessionHost. Operacje list, attach, claim, take, detach i close nadal używają transportu v1. Właściciel zachowuje kontrolę nad członkostwem, epoką i prawem zapisu. Dane terminala omijają router. AL.Runtime pozostaje osobnym programem. Pełny hosting i routing ModuleApps wymagają osobnej decyzji.
3. Przed przenosinami potwierdziliśmy aktualizację Desktop na jednym żywym hoście oraz równoległą pracę i powrót do starszej generacji. Następnie [skrypt migracji](../../../tools/Move-SolutionProjects.ps1) przeniósł 34 katalogi i zaktualizował 32 pliki. Drugi przebieg wykazał zgodność wszystkich 35 projektów z [rozwiązaniem](../../../AL.slnx). Układ obejmuje 14 projektów produkcyjnych, 13 programów testów jednostkowych i 8 projektów integracyjnych.
4. Powtórzyliśmy budowanie i próby po przenosinach. Identyfikator zgodności uwzględnia stabilne nazwy projektów i rozpoznane cele ProjectReference. Zmiana flagi, celu referencji lub kodu zaplecza pozostaje istotna. Publikacja i weryfikacja nadal sprawdzają rzeczywiste pliki oraz skróty. Katalog poprzednich narzędzi musi pochodzić z zaufanej kopii.

## Żywe procesy

| Próba | Obserwacja |
|---|---|
| Przed i po przenosinach, niezależne paczki | Host 45052 i proces testowego terminala 47380 zachowały PID, czas utworzenia i generację. Licznik wzrósł z 3 do 12, epoka z 1 do 3, przesunięcie z 586 do 760. Nowy klient odczytał wynik i uzyskał potwierdzenie wejścia. |
| Starsza paczka AVALONIA-Manager-modal04 i nowa generacja | Uruchomiono niezależnego właściciela, potem poprzedni klient wrócił do hosta 40000 i procesu 25084. Licznik wzrósł z 3 do 36. To powrót przez klienta zgodnego ze starym hostem. |
| Dwa obrazy Desktop w nowej paczce | Zachowany proces i generacja, obserwacja, przejęcie, potwierdzenie wejścia i wyjście po bezczynności. |

Próby uruchamiają własne instancje i proces TerminalFixture w ConPTY. Zmiana właściciela lub restart Windows nie przenosi pamięci procesu. Odzyskanie zapisanego układu i rozpoczęcie nowej powłoki to oddzielne operacje. Próba dwóch domyślnych instalacji zapisujących naprzemiennie do katalogów w osobnym profilu Windows pozostaje otwarta.

## Wyniki i poprawki

- Debug i Release, po 0 błędów i ostrzeżeń oraz 13/13 programów managed. DesktopDpi przeszedł w obu konfiguracjach dla 100, 125, 150 i 200%. Próba wstrzykuje stan połączonego katalogu. Produkcyjny widok nadal zachowuje układ po utracie połączenia.
- Native AOT Debug przeszedł self-test i probe. Release przeszedł dwukrotnie 8/8 na tej samej nowej paczce. WindowRecovery potwierdził Unicode, resize, lukę, ponowne rysowanie, Ctrl+C i sprzątanie. Launchery PowerShell przeszły z -BuildOnly -AuditInputs. Powtórne wywołanie Release zwróciło tę samą aplikację.
- Wcześniejsze próby ujawniły zerwanie kanału po anulowaniu odczytu zasobów, utratę fokusu po podziale i pozostawioną blokadę magazynu. Poprawiono te ścieżki. Próba kończenia sesji otwiera teraz menu przed kliknięciem, aby przejść rzeczywistą kontrolę uprawnień. Pojedynczej wcześniejszej zmiany stanu przy RestorePane nie udało się odtworzyć po dodaniu diagnostyki. Zachowano wszystkie asercje.
- R01 przed przenosinami przeszedł pełny przebieg z kolejkami, odmowami, odzyskaniem, wyścigami i bezczynnością. Po przenosinach ponownie przeszło 47/47 par managed i AOT. Listener przygotowuje odbiór dla wolnych miejsc przed uwierzytelnieniem klientów. Budżet 100 ms i limity 16/4 pozostały bez zmian. W pomiarach managed uzyskano 9/12 przed zmianą i 13/13 po zmianie, po zmianie AOT 5/5. Osiem par managed wykonano naprzemiennie. Koszt to więcej uchwytów oczekujących na połączenia. Wynik jednej maszyny nie wyklucza sporadycznych problemów.
- Na tej samej publikacji przeszło 11 dodatkowych uruchomień obejmujących terminal, własność, kanały, przydział zasobów, dwa okna, cztery scenariusze cyklu życia, izolację i wygasanie. Osiem par niezależnych instalacji zachowało izolację. W 24 przejściach wokół progu bezczynności 11 razy nastąpiła wymiana właściciela. Ostatni proces zakończył pracę.
- Przeszło 28 testów Pythona i odczyt danych RC06 z --archive. Dowody RC06 dotyczą oryginalnego wydania. Nie powtarzano godzinnego obciążenia, pomiarów kompozytora, Sandbox, fizycznego mieszanego DPI ani pełnego cyklu na innych systemach.

## Następny krok

Przed dodaniem tworzenia sesji do routera ustalić granicę rezerwacji miejsca i wycofania po błędzie. Zachować ścieżkę v1 jako wzorzec testów równoległego tworzenia, odmowy i zwalniania zasobów. Osobno zmierzyć koszt pełnego hostingu ModuleApps dla startu, pamięci i AOT.
