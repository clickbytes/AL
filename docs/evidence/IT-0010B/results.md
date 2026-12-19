# IT-0010B · lokalny broker AL i SoftwareGraph

[Decyzja G1](gate.md) · [Plan](../../plans/IT-0010B-IT-0011.md) · [Założenia](contract.md) · [Stan b4](baseline.json) · [Dziennik](checkpoints.md) · [SoftwareGraph](sg-results.md)

## Co weszło do b9

Dla IPC-01 klient rozróżnia zajęty znacznik właściciela, brak znacznika i brak możliwości jego odczytu. Po wysłaniu żądania nie ma automatycznego ponowienia. Dla IPC-02 właściciel przechowuje nadanie dla uwierzytelnionego procesu z czasem jego utworzenia. Ponowne połączenie nie przywraca cofniętego prawa. Operacja oczekująca na wykonanie wymaga zgodności bieżącego nadania i wersji polityki nadzorcy. Start handlera pozostaje punktem decyzji. Odczyt i pomiar mają oddzielne prawa. CLI ma tryb nadzorowany i własną diagnostykę odmów. [Instrukcja uruchomienia](../../../src/AL.Runtime/README.md) · [ADR](../../adr/R01.md)

| Etap | Najważniejszy wniosek |
|---|---|
| b4 → b5 | [Porównanie 1344 odpowiedzi](series/results.md) bez sygnału regresji. [Próba po wyjściu klienta](policy/b5-peer.log) wykazała zatrzymanie wpisu uprawnień. |
| b6 | [Sprzątanie i sterowanie prawami](policy/b6-results.md), [odczyt na granicy idle](transport/idle-edge-results.md) i [model terminów](transport/b6-results.md). |
| b7 | Wyodrębnienie wymiany. [Rzeczywiste terminy w pamięci](transport/b7-results.md). [Warstwy odmów](policy/b7-results.md). [Przegląd IPC-01](review/gate-transport.md) i [IPC-02](review/gate-auth.md) pozostawił luki w potwierdzeniu zachowania publikacji i kolejnych powrotów na Windows. |
| b8 | [Diagnostyka wewnątrz EXE](policy/b8-results.md) i [kontrolowana pauza odbiornika](transport/receiver-results.md). Niezależne oceny [polityki](review/auth-b8.md) i [transportu](review/transport-b8.md). |
| b9 | Jedyna zmiana kodu produktu względem b8 dotyczy sprawdzenia EOF i obowiązkowej odpowiedzi ze zgodnym ID po błędzie PID w diagnostyce. Nowa pełna kompilacja, testy i pomiary. |

## Kontrola spójności wydania

Z katalogu AL wykonano [verify.ps1](../../../tools/r01/verify.ps1) z parametrami `-Full -Sandbox` na przypiętej kopii ModuleApps 0.3.0. [Pełny log b9](rebuild-b9-01.log) ma kod wyjścia 0. Rewizja Abstractions zgodna z [bazą](baseline.json), brak zmian w upstream. Testy kompozycji, startu, zatrzymania i cofnięcia nieudanego startu zaliczone. [Skróty EXE i bibliotek](build/b9-artifacts.json) rozróżniają wydanie i programy testowe. [Manifest b9](run-b9/manifest.json) obejmuje 36 wejść runtime, kontraktów i weryfikacji CLI. [Migawka źródeł](run-b9/snapshot.json) umożliwia odtworzenie po dalszych zmianach.

- [47 par wyników CLI](run-b9/output.jsonl), identyczne wyjścia, błędy i kody zakończenia. [Wyścigi](race/b9/race.jsonl) dały 54 odpowiedzi i 12 zakończeń właścicieli. [Windows Sandbox](sandbox/b9/report.json) potwierdził uruchomienie tego samego AOT bez współdzielonego środowiska .NET, dwa wyniki CLI oraz status i pomiar w jednej generacji. EXE ma 3 872 256 bajtów. [Audyt](audit-b9.log).
- [Dwa tryby testów jednostkowych](build/b9-managed-suite.log), w tym [Native AOT](build/b9-aot-suite.log), potwierdziły utrzymanie miejsca po upływie budżetu, odmowę nadmiaru, dostępność statusu przy obciążeniu pomiarów i sprzątanie. W pojedynczej regresji 16 + 4 zamknięcie odczytów zajęło 4058 i 4059 ms. Potem status i pomiar działały w tej samej generacji.
- [Odtworzenie czasu i kolejki](transport/replay-b9.json). W każdym trybie 540 odczytów zakończonych przez termin w strumieniu pamięciowym, 30 prawidłowych powrotów. W kolejce na 330 odpowiedzi przypadło 135 pomiarów, 120 odmów i 75 statusów. Na rzeczywistych potokach po 120 odpowiedzi w próbie dwóch oczekujących pomiarów, bez odmów.
- [Powtarzana pauza wewnątrz odbiornika](transport/receiver-b9.json). W każdym trybie po 30 powrotów. Maksymalny czas do obu potwierdzeń 4309 ms w [managed](transport/b9-receiver-managed.log) i 4316 ms w [AOT](transport/b9-receiver-aot.log). Każdy klient wysłał prawidłową wiadomość. Pauza nastąpiła w adapterze testowym po odebraniu całości. Nie oznacza to wykonania serii niekompletnych transmisji.
- [Polityka](policy/b9.jsonl) w ośmiu generacjach dała 24 zgody i 36 odmów. Dwie dodatkowe odmowy startu bez właściwego potoku. [Diagnostyka](policy/selfcheck-b9.json) potwierdziła odmowę przed efektem i prawidłową kolejną operację na managed, AOT oraz samodzielnym EXE. Różne obrazy, wersja, generacja i wejście CLI mają po sześć odmów na wariant w pełnym logu.
- [Bezczynność](idle/b9.log). Przez około 60 s pomiaru na tryb, na 16 procesorach logicznych, brak mierzalnego przyrostu czasu CPU w granicach rozdzielczości licznika. Szczyty prywatnego zestawu roboczego 5,40 i 2,87 MiB, commit 8,23 i 4,83 MiB, RSS 29,63 i 11,46 MiB. Procesy zakończone po około 80 s. Dotyczy brokera bez terminala, okna i procesu powłoki.

## Jak odtworzyć

~~~powershell
rtk proxy python -B tools/r01/verify_it10b.py
rtk proxy python -B tools/r01/test_it10b.py -v
rtk proxy python -B tools/r01/audit.py --archive
~~~

Pierwsza komenda porównuje także bieżące źródła runtime. Po ich zmianie użyj wariantu `verify_it10b.py --archive` do kontroli historycznego wydania. Trzecia komenda dotyczy b4. [Testy zmian danych](test-it10b.log) sprawdzają podmianę publikacji, nieprawidłowy skutek odmowy, identyfikatory, klasyfikację odpowiedzi i brakujące przypadki. Odtworzenie oznacza sprawdzenie spójności zapisanych obserwacji. Nie uruchamia aplikacji ani nie potwierdza podpisem pochodzenia plików.

## Obserwacja dłuższa niż idle

W [dwóch próbach po 10 minut](series/continuity-results.md) poprawne były wszystkie 246 odpowiedzi. Porównanie okien wykazało zmianę mediany liczby uchwytów o +8 i −2, a mediany commit o +1,18 i +1,09 MiB. Bez przekroczenia progów diagnostycznych. Do powtórzenia na tych samych obrazach służy [skrypt ciągłości](../../../tests/Integration/broker_continuity.py). Zweryfikowany numer wersji b9 zastąpił w obserwacji wstępnie wskazane b7 po dodaniu diagnostyki odmów.

W [końcowej serii klientów CLI](series/candidate-b9.log) uzyskano 336 poprawnych odpowiedzi. Mediana i p95 czasu wywołania wraz z uruchomieniem procesu wyniosły 99,90 i 151,19 ms w managed oraz 19,03 i 23,42 ms w AOT. Próba dotyczy statusu i pomiaru. Nie opisuje opóźnienia klawisza w terminalu. [Łączny audyt](all-b9.log) zakończył się kodem 0.
