# Terminal Windows · pierwsza iteracja D1–D6

20.12.2026 · [Plan i graf prac](../../../plans/TERMINAL-DAILY.md). Praca lokalna na drzewie z wcześniejszymi zmianami. Bazowy plik silnika pochodzi z 91e9bdf. To odbiór części funkcji, pełna próba dnia pracy D9 pozostaje otwarta.

## Zmiany i odbiór

| Obszar | Wynik tej iteracji | Co pozostaje |
|---|---|---|
| D1/D4 | Paleta rozróżnia operację, cel i wariant. Nowe polecenia to Find in terminal, Copy selection, Paste, Select all loaded text oraz Scroll to bottom. Dla zapytania close pierwszeństwo ma dostępne odłączenie. | Migracja pozostałych pozycji opartych na etykietach, historia bezpiecznych operacji, wspólny katalog menu i skrótów. Identyfikatory przełączeń były wewnętrzne, bez zapisu na dysk. Rozdzielono je na operację i GUID bez adaptera. |
| D2 | Wspólny resolver kolorów pól edycji, fokusu, podpowiedzi i pasków palety. Test oblicza kontrast dla ośmiu motywów i sześciu kategorii. | Porównanie zrzutów rzeczywistych kontrolek, pełna typografia i wariant Comfortable. Wynik obliczeń nie dowodzi kontrastu każdego piksela. |
| D3/D5 | Odczyt historii bez pełnej kopii bufora oraz ponowne użycie tekstu dla kolejnych czytelników przy tym samym stanie. Tablica oddawana czytelnikowi pozostaje niezależna. | Zachowano limit R02 równy 100 wierszy. Stronicowanie wymaga kontraktu ze starszym hostem, granic pamięci i pomiaru transferu. |
| D6 | Wspólna ścieżka wklejania w głównym terminalu, podziale i osobnym oknie paneli. Kontrola celu po odczycie schowka i po dialogu. Bracketed paste zachowane. | Próby z rzeczywistym IME, aplikacjami TUI i utratą uprawnień przy interaktywnym dialogu w drugim oknie. |

## Porównanie historii

Polecenie `AL.Terminal.Tests.exe history-probe` w konfiguracji managed Release. Wariant A wykorzystuje ten sam program testowy i zastępuje wyłącznie `src/Terminal/AL.Terminal/Sessions/TerminalScreen.cs` wersją z 91e9bdf przez dodatkowy plik MSBuild w katalogu tymczasowym. Wariant B to lokalna implementacja z pojedynczym odczytem właściwości Cell.Text. Kolejność A B B A. Dla każdego trybu 32 próby rozgrzewki i 200 pomiarów w procesie, siatka 198×46 i pełne 100 wierszy historii. W trybie zmiennym każda próbka obejmuje dopisanie 150 znaków i CRLF. W obu trybach pomiar obejmuje utworzenie ramki.

| Próba | Zmiana · B/próbkę | Zmiana · µs/próbkę | Bez zmian · B/próbkę | Bez zmian · µs/próbkę |
|---|---:|---:|---:|---:|
| A1 | 3 602 786 | 2021,1 | 3 136 760 | 1123,6 |
| B1 | 1 387 134 | 1572,6 | 630 488 | 284,3 |
| B2 | 1 394 577 | 1643,4 | 630 488 | 279,9 |
| A2 | 3 771 919 | 2469,7 | 3 136 760 | 965,2 |

Średnia alokacja na wątku pomiarowym spadła o około 62% dla zmiennej historii i 80% przy ponownym odczycie. Czas na próbkę był niższy w obu powtórzeniach B. Pomiar nie obejmuje IPC, rysowania, pamięci całego procesu ani formatowania wyjścia PowerShell. Dla widocznych opóźnień nadal obowiązuje osobna [próba listowania](../Listing/results.md).

## Regresja i widok palety

- Kompilacja `AL.slnx` w Debug i Release zakończyła się bez ostrzeżeń i błędów. W obu konfiguracjach uruchomiono po 13 programów `*.Tests` oraz DesktopDpi. Wszystkie zwróciły kod 0. Po rozszerzeniu prób dialogu i zrzutów ponowiono DesktopDpi w obu konfiguracjach.
- `rtk proxy python -B -m unittest discover -s tools/r02` przechodzi 45/45.
- Windows x64 Native AOT. Publikacja `tools/r02/publish.py` z opcjami `--tests --retry-task-host` oraz `tools/r02/regression.py` przeszła weryfikację manifestów app i lab oraz 8/8 prób (self-test, probe, preview, vim-probe, workspace-probe, snapshot-probe, cli-probe, extension-probe). SHA-256 pliku AL.Desktop.exe to `d27e75617a078798a80ceae0b60348dc98c0557b5a2722b684ae9730cb8d9c7c`, a AL.SessionHost.exe to `cc34653fe9e0a8072d91458c599155f4bb7599e03e7ad6c290aead6758b8ea1d`. Te próby nie obejmują rzeczywistego restartu systemu.
- DesktopDpi sprawdza m.in. blokadę kopiowania bez zaznaczenia, wybór całej załadowanej treści, kopiowanie i otwarcie wyszukiwania przez paletę, wyłączenie wklejania w trybie obserwatora, osobny alternate buffer oraz anulowanie dialogu. Próby obliczeń kolorów są częścią AL.Desktop.Tests.
- Zmienna `AL_PALETTE_EVIDENCE` wskazuje katalog wyjściowy opcjonalnych zrzutów DesktopDpi. Powstały 32 obrazy dla ośmiu motywów przy 100%, 125%, 150% i 200%. Obejrzano [Carbon](Carbon.png) i [Arctic](Arctic.png) przy 100%. W Arctic podpowiedź pustego pola jest wizualnie słaba. Sprawdzić opacity szablonu Avalonia przed uznaniem kontrastu za zamknięty. Zrzuty przedstawiają testowy, rozłączony widok ustawień.

## Punkt wznowienia

Następny krok D3 to pomiar od znaku do echa w drugim panelu podczas przewijania dużego logu. W D5 porównać strony starszej historii z obecnym kosztem pojedynczej ramki. Dla D4 dokończyć dostęp do operacji ekranów i paneli z klawiatury. D7–D9 pozostają osobnymi zadaniami.

## L1–L5 · stan iteracji 20.12.2026

| Karta | Stan | Zakres potwierdzony | Granica odbioru |
|---|---|---|---|
| L1 · historia | Zaimplementowane i pokryte testami | Host udostępnia strony po 100 wierszy z zamrożonym offsetem; bufor ma limit 10 000 wierszy i 128 Ki znaków na stronę. Widok wczytuje starsze strony na żądanie, wyszukiwanie liczy tylko wiersze załadowane. | Oddzielna próba `history-probe` z dużym scrollbackiem i pomiar porównawczy nie zostały uruchomione. |
| L2 · responsywność | Zweryfikowane dla sondy laboratoryjnej | Dwa finalne powtórzenia po 200 próbek idle i burst. P95 obu grup mieści się w progach, nie wykryto strat, duplikatów ani timeoutów; offset producenta postępował, `DONE` został odebrany i narysowany. | Dwa panele CMD i syntetyczny strumień ANSI/CR nie reprezentują katalogu PowerShell z tysiącami plików. Callback Skia nie mierzy fizycznego wyświetlenia. |
| L3 · paleta i panele | Zaimplementowane i zweryfikowane | Paleta zawiera nawigację, fokus panelu, zoom/restore i wyrównanie podziałów. Kategorie, cele i nieaktywne polecenia sprawdza DesktopDpi oraz probe Native AOT. | Kolejne polecenia i ergonomia są nadal otwarte; to nie jest pełna mapa wszystkich operacji aplikacji. |
| L4 · motywy i skróty | Częściowo zweryfikowane | Osiem motywów pozostaje wbudowanych; preferencje skrótów są zapisywane. Dodano wybór fontu terminala 12/14/16/18/20 DIP z resetem do 15 DIP, zachowując jawne rozmiary paneli i migawek. | Domyślny rozmiar nie jest przekazywany do nowo otwieranych `PaneWorkspaceWindow`; przenoszenie jawnego rozmiaru panelu również wymaga uzupełnienia. Przywrócona migawka traktuje zapisany efektywny rozmiar jako jawny override. |
| L5 · przywracanie | Częściowo zweryfikowane | Automatyczny zapis układu i ostatniego workspace, ponowne otwarcie widoków oraz podłączenie do nadal działającego zgodnego hosta. Probe sprawdza przywrócony widok, aktywny terminal i sesję. | Nie wykonano restartu Windows. Gdy host zniknie lub zmieni generację, odtworzenie nowej powłoki wymaga działania użytkownika. Nie ma procesu daemon ani wznowienia rozmów Codex/Claude. Rezerwacja odzyskiwania nie obejmuje konkurencyjnych akcji w różnych oknach. |

### Końcowa weryfikacja

- `rtk proxy python -B -m unittest discover -s tools/r02`: **48/48**.
- `AL.slnx`: Debug i Release, po **14/14** programów regresji (13 programów `*.Tests` oraz DesktopDpi), bez ostrzeżeń i błędów. Czyste kompilacje po poprawkach trwały 56,8 s i 59,1 s.
- Native AOT Windows x64 z `--tests --disable-build-servers`: publikacja i manifesty app/lab poprawne. Pakiet lokalny: `C:\Users\ppotepa\AppData\Local\Temp\AL-Terminal-goal-final-20261220\native-final`; `app.json` zawiera 20 plików, `lab.json` 33. SHA-256 manifestu app: `35055c4de969df35abc4f05a988dfba962f23132ab9159d0158784f64dc9007e`.
- `tools/r02/regression.py`: **8/8** (self-test, probe, preview, vim, workspace, snapshot, CLI, extensions). Probe preview uprzednio czekał na stary tekst `No matches`; poprawiono go, by akceptował status wyszukiwania `No matches in loaded rows`.
- `tests/Integration/WindowRecovery/run.py`: **PASS** dla żywego hosta, odbudowy okna, przewijania, wejścia i sprzątania. To nie jest próba po restarcie systemu.
- Sonda `--perf contention` na finalnym pakiecie: dwa powtórzenia, po 200 próbek idle/burst. Wyniki P95:

| Powtórzenie | Idle P95 | Burst P95 | Utrata/duplikaty | Burst timeout |
|---|---:|---:|---:|---|
| 1 | 33,4176 ms | 50,2141 ms | 0 / 0 | brak |
| 2 | 33,2748 ms | 50,2120 ms | 0 / 0 | brak |

W obu próbach burst postępował po próbkach i znacznik końcowy doszedł do callbacku rysowania. Surowe raporty są w `native-final/contention/run1.json` i `run2.json`. Sonda nie mierzy czasu prezentacji przez kompozytor Windows.
- `run.ps1` domyślnie publikuje z `--disable-build-servers` i jednym workerem MSBuild na proces; `--Parallel` nadal może uruchomić dwa procesy publish równolegle. `run-debug.ps1` dziedziczy te opcje. Komunikat retry został skorygowany i ma test. Nie ma porównywalnego pomiaru A/B, więc nie deklaruję przyspieszenia kompilacji.
- CodeGraph ma aktualny indeks (1 247 plików, 17 314 węzłów). Zmiany lokalne, bez commit/push.

### Następny krok

1. Uzgodnić i wdrożyć globalną rezerwację odtwarzania terminala współdzielonego przez różne okna; dodać test dwóch równoczesnych odzyskań.
2. Przekazywać ustawienie fontu do odłączonych okien oraz zachować jawne rozmiary podczas przenoszenia panelu; testy z migawką i nowym panelem.
3. Zmierzyć rzeczywisty przypadek dużego `Get-ChildItem`/`ls` PowerShell przy stałych 800 i 8 000 wpisach, osobno zimny start i rozgrzane przewijanie.
4. Uruchomić `history-probe` dla granic 100/10 000 i dwóch czytelników. Osobną bramką pozostaje test po rzeczywistym restarcie Windows w jednorazowej VM oraz decyzja, czy host ma działać jako daemon.
