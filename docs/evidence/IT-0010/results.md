# IT-0010 · pojedynczy właściciel

**Broker headless działa w managed i Native AOT. Pilotaż rezerwacji zadań SG przeszedł. R01 pozostaje otwarte dla dalszych prób IPC.** [Warunki](plan.md), [decyzje R01](../../adr/R01.md), [instrukcja budowania i użycia](../../../src/AL.Runtime/README.md), [statyczny host i kompatybilność](../IT-0009/results.md). Wyniki dla Windows x64 z 18 grudnia 2026.

## Publikacja b4

| Sprawdzenie | Wynik |
|---|---|
| Budowa | [Managed](managed-b4-publish.log), [Native AOT](aot-b4-publish.log), [manifest](run-b4/manifest.json). Samodzielny EXE AOT 3 547 648 bajtów. Te same kontrakty i generowane konteksty, refleksja JSON wyłączona. |
| Zachowanie lokalne | [47 par](run-b4.log), [94 wyniki](run-b4/output.jsonl) porównane z oczekiwanym stdout, stderr i kodami. Przerwanie pustego i częściowego wejścia bez EOF w [managed](managed-b4-interrupt.log) i [AOT](aot-b4-interrupt.log). |
| Wyścig i restart | [Plan](race/plan.md), [raport](race/b4-linked.log), [dane](race/b4-linked/race.jsonl). Po trzy rundy na publikację. Ośmiu klientów w każdej wysłało łącznie 48 żądań. Sześć dodatkowych sprawdzeń po wyjściu. Odpowiedzi zgodne, jedna generacja na rundę, nowa po restarcie i 12 potwierdzonych wyjść właściciela. |
| Czasy | Dla 24 jednocześnie startujących wywołań z trzech rund w każdej wersji mediana / p95 wynoszą 386,0 / 423,9 ms managed oraz 192,9 / 219,2 ms AOT. Czas od startNs do endNs, p95 jako 23. element po sortowaniu. Narzut tworzenia procesów i wybór właściciela są wliczone. |
| Odmowy | [Dwa kierunki](peers-b4.log), po sześć odrzuceń i ponowny poprawny pomiar bez zmiany właściciela. Druga publikacja, brak właściciela dla generacji, stara generacja, błędna wersja, nadmiarowe pole i zbyt długie wejście. Ostatnie dwa przypadki odrzuca już CLI. |
| Termin i anulowanie | [Managed](unit-b4.log) i [AOT](testaot-b4.log). Upłynięcie czasu klienta nie usuwa aktywnej pracy. Przy rozłączeniu kontrola liczby prac 5 → 6 → 5. Zablokowany handler zwolniono jawnie, po czym broker zakończył pracę. Nie badano automatycznego zabicia zablokowanego kodu. |
| Sandbox | [Warunki](sandbox/plan.md), [raport b4](sandbox/b4/report.json). Ten sam EXE na obrazie 19041.6937 bez wykrytego współdzielonego .NET. Pomiar lokalny i odmowa, status brokera, powrót do tej samej generacji, 1920 komórek i prawidłowe wyjście. |

### Jak zmieniał się wynik

1. [Przed](before.jsonl) dwa statusy tej samej instancji trwały ponad 3,2 s każdy i zwracały innych właścicieli. [Po zmianie](after.jsonl) uruchamianie bez dziedziczenia uchwytów pozwoliło czytać EOF po 337 i 119 ms w tej parze. [Pierwsza recenzja](review.md) wykazała niedostateczną walidację odpowiedzi i ryzyko zaprzestania nasłuchu przy nadal zajętej kolejce.
2. W b2 dodano ścisłe schematy, zliczanie pracy i obserwację rozłączenia. [16 pomiarów](unit-pressure.log) zajęło całą pulę, a status błędnie sugerował brak właściciela. [Pierwszy Sandbox](sandbox/b2/report.json) zawiera też błąd skryptu przy wywołaniach lokalnych. [Wyjaśnienie](sandbox/correction.md) i [powtórka](sandbox/b2-repeat/report.json).
3. [b3](review-b3.md) zamyka oba zastrzeżenia pierwszego przeglądu i ogranicza pomiary do ośmiu. Przy 16 próbach otrzymano 8 jawnych odmów, status i 8 wyników po zwolnieniu pracy. [16 niedokończonych nagłówków](unit-partial.log) ponownie zablokowało odczyt statusu.
4. [b4](review-b4.md) osobno nasłuchuje na adresie statusu. Obie próby przeszły. Na tym adresie nie można wykonać pomiaru. Sprawdzono zamykanie po użyciu tylko jednego kanału. Zachowano [pierwszą serię](race/b4.log) i [dodatkową próbę ze skrótami bibliotek](race/provenance.md), ponieważ sam host managed ma identyczny skrót w różnych publikacjach.

## Bezczynność headless

[Metoda](idle/plan.md) i [61 próbek na publikację](idle/b4/idle.jsonl). Około 60,04 s pomiaru po rozgrzaniu, po jednym procesie na wariant b4. Poniżej mediany i maksima w MiB. [Pełne statystyki](idle/b4.log), porównawczo [b2](idle/b2.log) i [b3](idle/b3.log).

| Wariant | Prywatna rezydentna | Prywatny commit | RSS | Wyjście po statusie |
|---|---:|---:|---:|---:|
| managed | 4,66 / 5,62 | 7,42 / 8,47 | 28,46 / 29,48 | 80,003 s |
| Native AOT | 2,82 / 2,83 | 4,74 / 4,77 | 11,07 / 11,09 | 80,007 s |

W obu przebiegach brak mierzalnego przyrostu czasu CPU procesu na 16 procesorach logicznych. Rozdzielczość licznika ogranicza wniosek. W tej konfiguracji cele 30 MiB prywatnej pamięci i 0,2% CPU spełniono. Warunki dotyczą brokera bez GUI, PTY i workerów. W tle trwały inne prace. Brak danych o aktywnym i nieaktywnym oknie. Nie interpretować jako pomiaru całego terminala ani gwarancji budżetu przy wielu sesjach.

## SoftwareGraph

[Raport autora](sg/results.md), [opis komend](../../../tools/SoftwareGraph/Reservations/README.md) i [ponowienie przez prowadzącego](sg-review.log). Po włączeniu rezerwacji do zestawu 72/72. Weryfikacja niezależna od brokera. W sekcji chronionej wspólną blokadą sprawdzane są numer wersji, właściciel i termin. W pierwszych rezerwacjach, przejęciu i zatwierdzeniu wyniku wygrywał pojedynczy proces z ośmiu. Przeterminowane i wyparte wersje odrzucono, również dla ponownie użytej nazwy właściciela. Skrót dokumentuje treść dowodu, o poprawności wyniku rozstrzyga recenzja. Nie ma jeszcze blokowania nakładających się zakresów zapisu różnych zadań. [CodeGraph](../IT-0008B/cg/results.md) pozostaje NO_INDEX, SG07 wstrzymane.

## Kontrola i następny krok

~~~powershell
rtk proxy python -B tools/r01/audit.py
rtk proxy python -B tools/r01/test_audit.py
~~~

[Audyt b4](audit-b4.log) sprawdza aktualny kod, porównuje nagrania z publikacjami i przelicza wyniki bez uruchamiania binariów. [Pierwsza próba](audit-tests.log) wykazała różną wielkość liter SHA-256 i brak drugiej połowy trwającej serii. Porównujemy skróty po normalizacji liter. [Testy zmian raportu](audit-tests-02.log) odrzucają 14 podmian w pamięci, w tym wstawienie biblioteki b3. Audyt nie odtwarza automatycznie pracy zablokowanego handlera i nie stanowi podpisu artefaktów.

## Uzupełnienie po recenzji

[Próba 20 otwartych połączeń](pressure/recovery.md) na niezmienionym kodzie brokera wykazała niedostępność statusu przy jednoczesnym nasyceniu obu adresów. Serwer zakończył wszystkie niedokończone odczyty bez odesłania wyniku po [4053 ms managed](unit-recovery.log) oraz [4068 ms AOT](testaot-recovery.log) od rozpoczęcia podłączania. Klienci nie zamykali swoich uchwytów. Nowy pomiar i status potwierdziły tę samą generację. Dowód odzyskania dostępności nie usuwa ryzyka długotrwałego blokowania kolejnymi falami.

Skrypt budowania w [pierwszej próbie](rebuild-01.log) źle przekazał właściwość MSBuild przez funkcję PowerShell. Po ujęciu argumentów w cudzysłowy [pełny przebieg](rebuild-02.log) w osobnym katalogu odtworzył kompilację, testy, wyścigi, bezczynność i Sandbox. To odrębna kompilacja, z własnym skrótem EXE. Po dodaniu testu 20 połączeń [kolejna kompilacja](rebuild-03.log) przeszła zestaw podstawowy w managed i AOT. Potwierdzono ponownie [72 testy SoftwareGraph](sg-final.log). Ostatni [stan CodeGraph](cg-status.json) to kod 3, pusty ślad. Polecenie sprawdzające nie wywołało CodeGraph.

**Decyzja.** Minimalny warunek publikacji z §13/R01 ma pokrycie dla badanego hosta. Zgodnie z [planem](plan.md) R01 pozostaje otwarte przed IT-0011. Dla IPC-01 sprawdzić kolejne fale niepełnych ramek, sprawiedliwość dostępu do statusu i rozróżnienie przeciążenia od utraty właściciela. Dla IPC-02 przygotować politykę uprawnień, w tym zmianę po autoryzacji i ponowne połączenie. Same SID, PID i ścieżka EXE nie wystarczą. Nie rozpoczęto R02 ani SG07.
