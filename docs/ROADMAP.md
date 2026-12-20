# AL × ENTAGLE — wspólny plan implementacji

To plan wspólnej pracy AL i ENTAGLE (iteracje, bramki, SoftwareGraph). Priorytety samego produktu opisuje [ROADMAP.md](../ROADMAP.md) w katalogu głównym, a aktualną budowę [architektura](ARCHITECTURE.md). Plany i ich statusy są w [docs/plans](plans/README.md), dowody w [docs/evidence](evidence/README.md).

**Przegląd projektu 20.12.2026** · [Build, zmiany robocze, architektura, UX/UI i kolejka zadań dla kolejnego agenta](plans/PROJECT-REVIEW.md) · [Układ i wyrównanie interfejsu](plans/UI-LAYOUT-REVIEW.md) · [Higiena dysku i retencja buildów](evidence/DISK-HYGIENE-01/results.md)

[Terminal Windows do codziennej pracy](plans/TERMINAL-DAILY.md) · audyt palety, zgodności PTY, historii, motywów i przywracania pracy. Kolejność wdrożenia i próby odbiorowe dla Avalonia.

[Avalonia V4–V7](plans/AVALONIA-G2V-V4-V7.md) · [AL Home i wskaźniki zasobów](plans/AVALONIA-HOME.md) · [Pełna sesja, ekrany i terminale](plans/AVALONIA-SESSIONS.md) · [Odzyskiwanie sesji i zgodność hosta](plans/SESSION-CONTINUITY.md)

**Sterowanie sesjami M0–M5** · [Wyniki i ograniczenia](evidence/IT-0011B/ModuleApps/results.md) · [Plan i kryteria](plans/MODULEAPPS-SESSIONS.md). Wersja robocza obsługuje 15 żądań v1 i sześć zdarzeń wewnątrz SessionHost. [Wybór hostingu](adr/SESSION-MODULE-HOST.md) zachowuje ModuleApps Abstractions 0.3.0 i statyczny host AL. Osobno oceniamy poprawność, koszt zmiany i gotowość do publikacji.

**IT-0011B · 19.12.2026** · [Migracja projektów i sterowanie sesjami](evidence/IT-0011B/refactor.md). Wszystkie 35 projektów ma już katalogi zgodne z rozwiązaniem. Pierwsze sześć operacji korzysta z typowanych kontraktów ModuleApps. To punkt odniesienia A dla rozszerzenia routingu. PTY pozostaje na własnym kanale.

Wersja 1.1 · 2026-12-18 · Plan bazowy do aktualizacji po każdej iteracji

**Stan 2026-12-18** · [Przeglądy](evidence/IT-0008B/checkpoints.md) · [Decyzja R00](evidence/IT-0008C/gate.md) · [Decyzja R01](evidence/IT-0010B/gate.md) · [Wznowienie](../README.md) · [Decyzja CG07](adr/CG07.md)

**AL/R00 przyjęte w zakresie wykonalności na badanym Windows x64.** [Ta sama sesja](evidence/IT-0008C/combined/results.md) spełnia [GOV-03 v2](adr/GOV03.md). Historyczny próg szczytu pozostaje FAIL. Półgodzinna próba powrotu do działającego terminala potwierdziła 31 wizyt i 62 migawki po 15 wymuszonych zakończeniach klienta. Pełna historia po długim odłączeniu wymaga osobnego mechanizmu.

**AL/R01 przyjęte dla lokalnego brokera Windows x64.** [Host](evidence/IT-0009/results.md) i [lokalny broker](evidence/IT-0010/results.md) działają w managed i Native AOT. Dwa moduły, jedna generacja na wyścig, sterowanie pod obciążeniem. Przy 20 niekompletnych ramkach status był niedostępny do przywrócenia dostępu po około 4 s. [IT-0010B](evidence/IT-0010B/results.md) dodaje odróżnienie zajętości od braku właściciela, cykl uprawnień i diagnostykę odmów. [Powtarzana pauza odbiornika](evidence/IT-0010B/transport/receiver-results.md) nie obejmuje wielu niekompletnych transmisji z pierwotnego T2.

**[AL/R02 przyjęte na badanym Windows x64](evidence/IT-0011/gate.md).** [Okno Avalonia](../src/Apps/AL.Desktop/README.md) i właściciel sesji mają oddzielne publikacje Native AOT w jednej paczce. Powrót do żywego procesu, role w dwóch oknach i utrata właściciela mają [osobne testy](evidence/IT-0011/review/resolution.md). [Decyzje R02](adr/R02.md) określają granice odtwarzania i ochrony.

**Następny krok · otwarte bramki R06 i R07.** [Paczka Windows z dwoma umiejscowieniami](evidence/IT-0017/placement.md) przeszła osiem prób, w tym przejęcie i zamknięcie sesji, wyjście podczas handshake i budżety Windows Job pod równoległym obciążeniem. [Provider tworzący sesję przez rozszerzenie](evidence/IT-0017/provider.md) również przeszedł próbę Native AOT. Pozostało negocjowanie kontraktów wznowienia. Dla R06 połączyć [rejestr właściciela, kontrakt i warunkowy zapis w SQLite](evidence/IT-0016/reconciliation.md) ze zweryfikowanym adapterem i transportem potwierdzeń. Restart Windows i Linux AOT dla magazynu, mieszane DPI oraz pomiary opóźnień wielu grup pozostają otwarte.

**SoftwareGraph w AL.** [Wznowienie IT-0011](evidence/IT-0011/handoff/results.md) ma osobną ocenę. Import, plan, dowody, [wersjonowane przekazanie](evidence/IT-0008C/handoff/results.md) i [rezerwacje](evidence/IT-0010/sg/results.md) działają lokalnie. [Wspólne pliki](evidence/IT-0010B/sg-conflicts/results.md) w różnych zadaniach są wykrywane po zgłoszeniu zakresu zapisu. [Rekurencyjne zakresy](evidence/IT-0010B/sg-scope/results.md) obejmują nowe podkatalogi. [Brak indeksu CodeGraph](evidence/IT-0008B/cg/results.md) pozostawia SG06 i pomiar rzeczywistego wpływu zmian otwarte. SG07 oczekuje. ENTAGLE bez zmian.

| Raport | Najważniejszy wynik |
|---|---|
| [IT-0001](evidence/IT-0001/results.md) | Punkt odniesienia ModuleApps i ręczny wzorzec R00 |
| [IT-0002](evidence/IT-0002/results.md) | Publikacja AOT i managed, import §13 i §14.2 |
| [IT-0003](evidence/IT-0003/results.md) | ConPTY, VT i planowanie zależności |
| [IT-0004](evidence/IT-0004/results.md) | Start kontrolowany i odmowa przypisania |
| [IT-0005](evidence/IT-0005/results.md) | CPU, pamięć, ciągłość i porównanie pakietu z pełnym dokumentem |
| [IT-0006](evidence/IT-0006/results.md) | IPC i opcjonalny adapter CLI |
| [IT-0007](evidence/IT-0007/results.md) | Awarie, aktualność dowodów i wiązania Roslyn |
| [IT-0008](evidence/IT-0008/results.md) | Odtworzenie, decyzje i przejęcie pracy przez świeżą sesję |
| [IT-0008B](evidence/IT-0008B/results.md) | Czysty Windows, rezerwacja pamięci, tożsamość procesu, żywe IPC, wersjonowanie przekazania |
| [IT-0008C](evidence/IT-0008C/results.md) | Powiadomienia z jądra, współdzielony limit grupy i koszt sterowania pod obciążeniem |
| [IT-0009](evidence/IT-0009/results.md) | Kompozycja statyczna, ograniczona kolejka, zgodność CLI i testy ModuleApps |
| [IT-0010](evidence/IT-0010/results.md) | Właściciel brokera, rezerwacja zadania, testy nasycenia, pomiar bezczynności i Sandbox |
| [IT-0010B](evidence/IT-0010B/results.md) | Powrót obu kanałów, wersjonowanie praw, sprawdzenie odmów na publikacji, rekurencyjne zakresy i konflikty zapisu |
| [IT-0011](evidence/IT-0011/results.md) | Desktop Native AOT, ConPTY, przejęcie wejścia, historia VT, pomiary i przekazanie SG04 |

| Odcinek | Rezultat w AL | Rezultat dla pracy agentów |
|---|---|---|
| [IT-0001 do IT-0008](#start) | Powłoka z kontrolą procesów przetrwa utratę klienta | Agent znajdzie wymagania, kod i dowody oraz przekaże zadanie następcy |
| [IT-0009 do IT-0013](#runtime) | Runtime, desktop, język poleceń, kontrola zasobów | Analiza rzeczywistego kodu C#, kontraktów i zmian |
| [IT-0014 do IT-0017](#produkt) | Odzyskiwanie workspace, agenci CLI i rozszerzenia | Weryfikacja zmian między językami i współpraca wielu agentów |
| [IT-0018 do IT-0021](#integracje) | MCP, LAB, dostęp zdalny i Linux | Sprawdzenie uprawnień, odtwarzalności, synchronizacji i historii |
| [IT-0022 do IT-0024](#wydanie) | Pomiary, stabilizacja i decyzja o wydaniu | Audyt pochodzenia artefaktów i ocena opłacalności narzędzi |

**Dokumenty źródłowe** — [specyfikacja AL, §13–15](../START.MD#13-roadmap-krok-po-kroku), [model SoftwareGraph i audyt CodeGraph](SOFTWAREGRAPH.md), [architektura ENTAGLE](https://github.com/clickbytes/ENTAGLE/blob/main/docs/ARCHITECTURE.md) i [etapy ENTAGLE](https://github.com/clickbytes/ENTAGLE/blob/main/docs/ROADMAP.md). Ten plan ustala kolejność prac i wspólne próby. Szczegółowe kryteria odbioru obowiązują w całości w projektach źródłowych.

## Jak czytać plan

- **AL/Rxx** oznacza kamień milowy produktu. **ENTAGLE/Rxx** oznacza etap formatu i silnika. **SGxx** oraz **CGxx** odnoszą się do pilotażu i audytu z SOFTWAREGRAPH.md. Ten sam numer Rxx w różnych projektach ma inne znaczenie.
- **IT-xxxx** łączy prace wokół jednego pytania. Identyfikatory konkretnych zadań mają postać `IT-0004/AL/01`, `IT-0004/SG/01`, `IT-0004/CG/01`, `IT-0004/EVAL/01`. Powtórzenie testu dostaje nowy numer próby. Podział iteracji zachowuje pierwotne ID i dodaje powiązane zadania.
- W tabelach **po 03** oznacza zależność od wyniku IT-0003 w danej kolumnie. Zależności między ścieżkami są zapisane jawnie. Wspólna ocena wymaga obu wejść. Kolejność w tabeli jest proponowaną kolejnością integracji. Czas sesji i liczba zakończonych iteracji to osobne wielkości.
- AL dostarcza przypadki użycia. Problemy zaobserwowane podczas pracy trafiają do rejestru z kosztem, reprodukcją i hipotezą usprawnienia. Najpierw mierzymy problem, potem sprawdzamy poprawkę na tym samym zadaniu. Reguła specyficzna dla AL zostaje w produkcie. Uogólnienie testujemy na drugim przypadku.
- Do czasu gotowości SoftwareGraph zapisujemy wyniki ręcznie. Awaria indeksu lub brak ERF nie zatrzymują prac nad AL. Jeżeli narzędzie nie daje mierzalnej korzyści, zachowujemy wynik próby i ograniczamy dalszy zakres.

<a id="start"></a>
## Faza A — wykonalność i pierwszy pełny cykl

**Cel** — sprawdzić, czy agent może doprowadzić do zaliczenia rzeczywistego AL/R00, przekazując część pracy następcy. Na tym etapie używamy osobnego klienta testowego, który można zakończyć bez zabijania właściciela PTY.

| Iteracja | Produkt AL/R00 | SoftwareGraph i CodeGraph | Wspólna próba i dowód |
|---|---|---|---|
| IT-0001 | Przypiąć ModuleApps 0.3.0, opisać Windows x64, SDK, narzędzia AOT. Odtworzyć build i testy w osobnym checkout. | SG00 i CG00. Uzgodnić minimalny rekord, ręcznie oznaczyć R00 i zbadać pochodzenie CodeGraph 1.6.7. | Odłożyć pytania i wzorzec odpowiedzi do niezależnego porównania. Zachować log bazowy, wersje, skróty i wynik pracy z samym Markdown. |
| IT-0002 | Po 01. Zbudować dwa statyczne moduły, query, event, kolejkę z limitem i generowany JSON. Uruchomić managed oraz AOT win-x64. | Po 01. SG01 importuje etapy i kryteria. CG01 mapuje możliwości językowe na małych przykładach. | AOT-01 na opublikowanym EXE. Dwa importy dają identyczne ID. Raport braków pokazuje różnicę między kryterium i wynikiem. |
| IT-0003 | Po 01. Uruchomić PowerShell i testowe TUI przez ConPTY. Sprawdzić Unicode, wejście, zmianę rozmiaru, Ctrl+C i exit. Porównać silniki VT i licencje. | Po 02. SG02 buduje zależności, SG03 przypina bajty źródeł z Git i bez Git. CG02 sprawdza tożsamość symboli. | PTY-01 i zapis strumienia do odtworzenia. Raport poprawnie wskazuje blokadę, cykl, nieznany cel i zmianę nazwy. |
| IT-0004 | Po 03. Uruchomić zawieszony proces, przypisać do Job Object przed wykonaniem kodu, sprawdzić potomka i wymuszoną odmowę przypisania. | Po 03. SG05 w pierwszym zakresie rejestruje próbę i jej wejścia. CG03 porównuje JSON CLI, MCP i API. | GOV-02. W próbie odmownej kod użytkownika nie zapisuje znacznika. Rejestr odróżnia pomyślną próbę negatywną od niewykonanego testu. |
| IT-0005 | Po 04. W tej samej sesji mierzyć CPU i pamięć commit drzewa. Odłączyć i zakończyć klienta, podłączyć kolejnego, sprawdzić licznik, wejście i sprzątanie. | Po 03. SG04 przygotowuje kontekst i przekazanie bez rozmowy. CG04 sprawdza eksport, usunięcia i przerwanie aktualizacji. | SESS-01, GOV-01, GOV-02 i GOV-03. Nowy agent ma wskazać brakujący pomiar i rozpoznać właściciela sesji. Zachować surowe próbki i wynik próby A/B. |
| IT-0006 | Po 02 i 03. Porównać wywołania lokalne i named pipes dla małych komend oraz dużego strumienia. Zbadać anulowanie i przepełnienie. | Po 04 i 05. CG05 buduje adapter CLI tylko do odczytu. SG06 łączy zadanie z symbolem i sugerowanymi testami. | IPC-01, PTY-02, PERF-06 i PERF-07 na dostępnym zakresie. Sprawdzić timeout, błędny JSON i obcą rewizję. Brak indeksu pozostawia dostęp do dokumentów. |
| IT-0007 | Po 05 i 06. Powtórzyć test pod obciążeniem, wymusić awarię właściciela i klienta osobno. Sprawdzić PID reuse oraz zakończenie drzewa. | Po 06. Dokończyć SG05. CG06 porównuje wyniki z ręcznym wzorcem i Roslyn. Zmienić kopię kryterium i sprawdzić STALE. | Zestawić fałszywe i pominięte zależności. Wariant C uruchomić na tej samej rewizji co powtórzone A i B. Podpowiedź testu nie zalicza kryterium. |
| IT-0008 | Po 02–07. Odtworzyć R00 z czystego środowiska. Zapisać ADR dla VT, transportu, placementu, AOT oraz Job Object z ConPTY. | Po 07. CG07 rozstrzyga CLI, API, fork i submodule. Zakończyć SG06 po teście zgodności oraz niezależnej recenzji. | Dwie osobne decyzje o gotowości. Dla AL wymagane pełne §13/R00. Dla narzędzi wymagane odtwarzalne przekazanie i wyniki CG00–07. Zapisać koszt oraz ograniczenia. |

### Karta startowa IT-0001

[Procedura wykonania, polecenia i klucz oceny](evidence/IT-0001/plan.md). Do izolowanej próby EVAL/01 przekazać wyłącznie START.MD i polecenie z §6 planu.

**Pytanie** — czy z samej specyfikacji i przypiętego środowiska da się jednoznacznie odtworzyć pierwsze zadanie, jego zależności i warunek zaliczenia?

| ID w IT-0001 | Właściciel i zakres | Działanie | Oczekiwany artefakt |
|---|---|---|---|
| AL/01 | Inżynier AL · osobny checkout | Zapisać OS, architekturę, SDK, kompilator natywny, pamięć i liczbę procesorów logicznych. Zweryfikować commit ModuleApps 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e. | Manifest środowiska, źródło pobrania i dokładna rewizja. |
| AL/02 | Inżynier AL · po AL/01 | Odtworzyć polecenia build/test z przypiętej wersji. Zanotować kody wyjścia i błędy zależności. | Logi źródłowe, liczba testów i kroki reprodukcji. |
| SG/01 | Inżynier SG · dane wzorcowe | Zapisać SHA-256 START.MD, odwzorować R00, SESS-01 i GOV-01–03 na zadania, kryteria oraz odwołania do fragmentów. Dodać błędny rekord z brakującym celem. | Wzorzec, schemat i lista oczekiwanych błędów. |
| CG/01 | Badanie narzędzia · poza kodem AL | Zidentyfikować źródła, licencję i wersję paczki. Prześledzić zapytanie od wejścia do wyniku. Zapisać nieustalone elementy. | Mapa wywołań i lista luk do CG01–03. |
| EVAL/01 | Recenzent · osobna próba | Przed ujawnieniem wzorca zlecić świeżej sesji odczyt START.MD. Zapytać, co wykonać, czego dowieść, jak wykryć błędne przypisanie i co już potwierdzono. | Odpowiedź, czas, koszt kontekstu lub NOT RUN oraz rozbieżności względem SG/01. |
| EVAL/02 | Prowadzący · integracja | Sprawdzić zgodność materiałów z rewizją, odtworzyć krytyczny wynik, ustalić pierwsze gotowe zadania IT-0002 i IT-0003. | Raport z osobnym stanem AL, SG, CG oraz przekazaniem pracy. |

Przy braku dostępu do przypiętej wersji ModuleApps oznaczyć AL/02 jako BLOCKED i kontynuować SG/01, CG/01 oraz EVAL/01. Przy braku indeksu w AL korzystać z dokumentacji i ręcznego wzorca. Decyzja o indeksowaniu nowego repozytorium należy do użytkownika.

<a id="runtime"></a>
## Faza B — runtime, desktop i zasoby

| Iteracja | AL i zależności | SoftwareGraph i ENTAGLE | Wspólna próba i dowód |
|---|---|---|---|
| IT-0009 | AL/R01 po zaliczeniu R00. Wydzielić statyczną kompozycję, typed dispatcher, kontrakty, fabryki i JSON contexts. | SG07 po SG06. Odczytać projekt MSBuild i konfigurację, porównać symbole z Roslyn i prześledzić komendę do handlera. | Managed i AOT zwracają zgodne wyniki. Zmiana handlera wskazuje konsumentów. Zachować wynik testów zgodności ModuleApps i listę rozbieżności. |
| IT-0010 | AL/R01 po 09. Uruchomić pojedynczy broker, negocjację wersji, kontrolę klienta, deadline i zamknięcie po bezczynności. | Po SG04–05. Dodać do zadań rezerwację z właścicielem, wersją i terminem. Testować równoczesne żądania i zapis po wygaśnięciu. | IPC-01 i IPC-02. Jeden właściciel sesji i jeden właściciel zadania w dwóch odrębnych testach. Zmierzyć PERF-01 i PERF-03. |
| IT-0011 | AL/R02 po R01. Połączyć Avalonia z VT, dwoma klientami, historią, zmianą rozmiaru i przejęciem wejścia. | Po SG04. Prowadzić przekazanie zadania również dla zmian w samym SoftwareGraph. Zapisać sposób ręcznego powrotu do planu. | PTY-01, PTY-02, SESS-01 i SESS-02 po awarii GUI. Osobno zbadać utratę kontekstu AI. Zmierzyć PERF-02, PERF-04 i PERF-05. |
| IT-0011B | Po 11. Trzy projekty wyglądu, system stylów, osiem wbudowanych motywów i podgląd bez restartu. | Powiązać token, widok i wynik wizualny. | B4 na AOT, zachowanie sesji i prawa do pisania, kontrola DPI i kontrastu. |
| IT-0011C | Po 11B. Pasek okna, zakładki, eksplorator sesji, role, skróty i stopka. | Powiązać widok, sesję i epokę. | Dwa okna, trzy karty, odłączenie i przejęcie bez przekierowania wejścia. |
| IT-0011D | D1 po B0, integracja po 11C. Jeden przycisk nowej sesji, automatyczny profil i adaptery platform. | Zapisać wyniki według systemu i profilu. | Windows z wyborem zapasowym, jawne błędy. Linux PTY osobno jako próba przed R10. |
| IT-0012 | AL/R03 po R01 i R02. Zbudować rejestr, parser ALC, walidację, autouzupełnianie, podgląd i wykonanie zmiany w UI. | Po SG07. Wyprowadzić relacje od deklaracji capability do komendy, walidatora, handlera i dokumentacji. | ALC-01 i lokalna część REG-01. Zmiana rozmiaru fontu jest widoczna po odczycie. Usunięcie operacji w kopii wskazuje odwołania wymagające aktualizacji. |
| IT-0012B | Po 12. AL Shell v0.1 bez zależności od UI i jawny tryb Commands. | Prześledzić drogę wejścia do handlera albo PTY. | Polecenia ALC nie trafiają do powłoki. TUI otrzymuje własne klawisze. |
| IT-0012C | Po 12B. Historia Commands, sugestie, edytor i eksperyment z promptem. | Powiązać źródło sugestii z rejestrem i testami prywatności. | Bez zapisu wejścia PTY i sekretów. Brak integracji zachowuje natywny prompt. |
| IT-0013 | AL/R04 po R00–R02. Dodać budżety root, domen i sesji, atomową rezerwację, telemetrię, polityki i ograniczenia platformy. | Po SG05. Powiązać pomiary z topologią CPU, limitem, wersją i obciążeniem. Dla zmiany budżetu oznaczyć właściwe wyniki jako nieaktualne. | GOV-01, GOV-02, GOV-03, GOV-04, GOV-05 i GOV-06. Sprawdzić aktualizację pod obciążeniem, odłączenie GUI i zgodność z ALC po 12. |

IT-0012 i IT-0013 mogą postępować równolegle po uzgodnieniu kontraktu zasobów. Do zamknięcia AL/R04 wymagamy wspólnej próby odczytu i zmiany budżetu. Dla zagnieżdżonych Job Objects zapisać osobno żądany procent hosta, wartość przekazaną do OS i wynik pomiaru.

<a id="produkt"></a>
## Faza C — wydanie do codziennej pracy

| Iteracja | AL i zależności | SoftwareGraph i ENTAGLE | Wspólna próba i dowód |
|---|---|---|---|
| IT-0014 | AL/R05 po R02–R04 i 12C. Zbudować układ 2×2, profile, focus, motywy, skróty, wyszukiwanie i obsługę DPI. | Po SG07. Dla refaktoryzacji UI zapisać powiązania widoków, profili i sesji. Zbadać błędne wskazania grafu przy zmianie nazwy. | UI-01, SESS-02 i pomiar opóźnień wielu paneli. Dwie osoby lub sesje agenta niezależnie wskazują właściciela wejścia. |
| IT-0015 | AL/R05 po 14. Wdrożyć transakcyjne migawki SQLite, migrację, retencję i odtworzenie wybranego panelu. | Po SG03–05. Przenieść przekazanie zadania do wersjonowanych rekordów Lite i sprawdzić odbudowę indeksu bez utraty historii. | SESS-03 i SESS-04 na opublikowanym AOT. Próby restartu Windows, pełnego dysku, przerwanej migracji oraz testowego sekretu. Osobno odtworzyć zadanie z rekordów. |
| IT-0016 | AL/R06 po R02, R04 i R05. Wykrywać CLI, uruchamiać GenericCLI, dodać zweryfikowane adaptery i kontrolowane wznowienie. | Po 10 i 11. Sprawdzić przekazanie zadania między różnymi klientami AI. Zachować identyfikatory rozmów tylko w dozwolonym zakresie. | DISC-01 i SESS-05. Próba równoczesnego wznowienia tworzy najwyżej jedną generację. Przekazanie zachowuje blokady i ograniczenia. Brak dostępnego CLI odnotować osobno. |
| IT-0017 | AL/R07 po R01, R03 i R04. Zaimplementować instalację, handshake, strumienie, limity, drain, awarię i ponowną aktywację zewnętrznego EXE. | SG08 po SG07 na przykładach Rust, Python i TypeScript. SG09 po dwóch działających analizatorach konsumentów schematu. | AOT-02, EXT-01 i IPC-02. Zmienić SessionInfo w kopii. Sprawdzić wskazania co najmniej dwóch klientów oraz odrzucenie niezgodnego protokołu. |

**Przegląd pierwszego używalnego wydania** — po R05–R07 uruchomić dwa dostępne CLI w osobnych domenach, zmienić układ, odłączyć GUI i wrócić do pracy. Zestawić zachowanie po restarcie i po utracie klienta. Zapisać wspierane adaptery, wyniki na rzeczywistych instalacjach i przypadki sprawdzone wyłącznie na danych testowych. Prace nad IT-0017 mogą ruszyć równolegle z IT-0014.

<a id="integracje"></a>
## Faza D — integracje i drugi przypadek użycia

| Iteracja | AL i zależności | SoftwareGraph i ENTAGLE | Wspólna próba i dowód |
|---|---|---|---|
| IT-0018 | AL/R08 po R03, R04, R06 i R07. Udostępnić kontrolowane operacje MCP i planowanie Ask AL z zatwierdzaniem skutków. | Po SG04–06. Udostępnić odczyt wycinka grafu, budżet, pochodzenie, pominięcia i kursor. Sprawdzić zapisy z osobnymi uprawnieniami. | REG-01 w pełnym zakresie oraz AI-01. Porównać plan ALC i NLP. Nieufny log nie podnosi limitu, a klient tylko do odczytu nie modyfikuje zadań. |
| IT-0019 | AL/R09 po R07, R08 i uzgodnieniu kontraktu PULSE. Obsłużyć zlecenie, postęp, anulowanie, wynik i rozłączenie. | Porównać ResearchGraph i SoftwareGraph na dwóch małych zestawach danych. Zachować odrębne reguły prerejestracji, akceptacji i publikacji. | LAB-01. Prześledzić wynik do wejść. Zweryfikować próbę ujemną i brak automatycznego uznania wyniku za odkrycie. Test rzeczywisty wymaga dostępnego API. |
| IT-0020 | AL/R10 po R05 i R07 oraz próbach protokołów. Uruchomić SSH, SFTP, FTPS, zdalne podłączenie do AL i osobną ocenę RDP. | Po SG09. Zapisać zależności protokołów i ograniczenia wersji. Przetestować przekazanie zadania przy niepełnym grafie i utracie sieci. | REM-01 i SESS-06. Sprawdzić zmianę klucza hosta, anulowanie transferu, granice ścieżek i utratę klienta. Każdy protokół ma osobny wynik. |
| IT-0021 | AL/R10 po R05 i R07. Dodać POSIX PTY, delegowane cgroups v2, dostęp do gniazd i publish linux-x64. Zbadać możliwości macOS. | SG11 po SG07 i SG09. Prześledzić przeniesienie, zmianę nazwy, podział i scalenie implementacji platformowych. | Powtórzyć PTY-01, GOV-02 i SESS-01 na Linux. Opublikować macierz możliwości z różnicami miar pamięci. Niejednoznaczne powiązania wymagają oceny. |

IT-0020 i IT-0021 mogą postępować niezależnie od integracji PULSE. W razie braku rzeczywistego endpointu zapisać NOT RUN i dokładnie wskazać, której deklaracji wsparcia nie można jeszcze potwierdzić.

<a id="wydanie"></a>
## Faza E — stabilizacja, ocena i wydanie

| Iteracja | AL/R11 | SoftwareGraph i ENTAGLE | Wspólna próba i dowód |
|---|---|---|---|
| IT-0022 | Po ustaleniu zakresu wydania. Porównać managed/AOT, lokalne wywołania/IPC, 1/4/16/32 sesje i 1/2/4 workery. Strojenie autoskalera rozpocząć po pomiarze bazowym. | SG10 po SG05 i dostępności artefaktów. Powiązać build, narzędzia, środowisko, test i wynik. Zmierzyć narzut aktywnego indeksowania. | PERF-01, PERF-02, PERF-03, PERF-04, PERF-05, PERF-06, PERF-07 i PERF-08. Surowe próbki, mediana, p95, ograniczenia i wyniki niekorzystne. |
| IT-0023 | Po 22. Przeprowadzić długie obciążenie, testy awarii, fuzzing parserów, przegląd dostępu, aktualizację i wycofanie wersji. | Po SG10–11. Odtworzyć historię decyzji i dowody dwóch wersji. Jeżeli ERF osiągnął gotowość, przeprowadzić migrację próbną na kopii. | SAFE-01. Sprawdzić zgodność źródeł, wyników, skrótów i wersji po rollbacku. Utratę danych lub uprawnień traktować jako blokadę wdrożenia. |
| IT-0024 | Po 23 i zamknięciu wymaganych bramek. Zbudować pakiety dla wspieranych platform, sumy kontrolne, wykaz zależności, przewodniki i listę ograniczeń. | Powtórzyć porównanie A/B/C, przejrzeć DEV-01–10 i ADR. Wybrać funkcje utrzymywane w AL, SoftwareGraph i wspólnym Core. | Niezależnie ocenić gotowość AL, narzędzi i migracji. Każda deklaracja wsparcia wskazuje wersję i dowód. Zapisać decyzję wydawniczą oraz następny zakres prac. |

<a id="entagle"></a>
## Ścieżka silnika ENTAGLE i przejście z Lite

Etapy poniżej mają własny przebieg. Okna IT pokazują, kiedy AL może dostarczyć przypadek lub skorzystać z wyniku. Stan ENTAGLE weryfikujemy z przypiętą rewizją jego repozytorium. Przejście testu pilota nie zamyka automatycznie etapu silnika.

| Etap i okno współpracy | Implementacja i odbiór po stronie ENTAGLE |
|---|---|
| ENTAGLE/R00 · 01–02 | Porównać Git, przechowywanie semantyczne i adresowanie treścią. Spisać różnice i ograniczenia dla badań oraz AL. |
| ENTAGLE/R01 · 01–03 | Zdefiniować niezależny od domeny model ID, rewizji, relacji i snapshotu. Przetestować poprawne oraz uszkodzone przykłady obu profili. |
| ENTAGLE/R02 · 03–05 | Zaimplementować kanoniczne kodowanie. Porównać hashe z dwóch niezależnych implementacji lub dekoderów i wykryć naruszenie integralności. |
| ENTAGLE/R03 · 04–08 | Zapisać niezmienne bloki i mapę korzenia w prostym magazynie plikowym. Sprawdzić zapis warunkowy ref, awarię transakcji i odtworzenie historii. |
| ENTAGLE/R04 · 05–10 | Zbudować deterministyczne zapytania z limitem i obsługą częściowego grafu. Testować wspólnego przodka, scalanie i jawny konflikt. |
| ENTAGLE/R05 · 09–13 | Zaimportować kopię rekordów ResearchGraph. Porównać liczności, relacje, ID, sekcje, dowody i wyniki dotychczasowych zapytań. |
| ENTAGLE/R06 · 11–15 | Zachować prerejestrację, wersje wejść, wyniki ujemne, odrębność iteracji i wydań oraz decyzje autora. |
| ENTAGLE/R07 · 14–17 | Wdrożyć negocjację wersji RSP/EPP, anulowanie i uprawnienia. Testować niezgodne schematy oraz błędne dane. |
| ENTAGLE/R08 · 16–18 | Sprawdzić zgodność odczytu MCP, pochodzenie, budżety, kursory i liczbę pominiętych relacji. Odrzucić zapis bez uprawnień. |
| ENTAGLE/R09 · 17–20 | Import i odtworzenie z Git. Porównać bajty, ścieżki, tryby i obsługiwane dowiązania. Zweryfikować raport strat i odtworzenie metadanych towarzyszących. |
| ENTAGLE/R10 · 19–21 | Sprawdzić częściową replikę, przerwany transfer, równoczesne zmiany, integralność i autoryzację. |
| ENTAGLE/R11 · 20–23 | Odtworzyć C# bez utraty bajtów. Wygenerować graf Roslyn, porównać wpływ zmian z CodeGraph i wzorcem SG07. |
| ENTAGLE/R12 · 22–24 | Ocenić integracje PULSE/LINKZ na dostępnych danych, obciążenie badawcze i syntetyczną federację. Zapisać wyniki dla AL oddzielnie. |

**Migracja** — do czasu gotowości właściwych etapów używać rekordów Lite i odbudowywalnego indeksu. Przed przełączeniem zapisu na ERF przypiąć kopię, zaimportować ją do osobnego magazynu i porównać ID, bajty, rewizje, relacje, wyniki zapytań, uprawnienia i historię dowodów. Przećwiczyć powrót do kopii oraz rozliczenie zmian od chwili eksportu. Przy rozbieżności zachować poprzedni zapis jako źródło prawdy. Wydanie formatu wymaga własnego przeglądu zgodności i dowodów.

## Prowadzenie iteracji

**Zespół i odpowiedzialność.** Prowadzący wybiera gotowe zadania, uzgadnia kontrakty, prowadzi listę zależności i integruje wyniki. Inżynier AL odpowiada za zmianę produktu, inżynier narzędzi za SG/CG, a recenzent za niezależną próbę i odtworzenie krytycznego wyniku. Role przydzielamy według dostępnych osób i agentów. Przy pracy samodzielnej wykonać osobny przegląd i zaznaczyć ograniczenie niezależności. Jeden właściciel edytuje dany plik w danym czasie. Zmiany wspólnego kontraktu uzgodnić przed równoległą implementacją.

| Okno przykładowej sesji | Działanie prowadzącego i zespołu |
|---|---|
| 0–5 min | Odczytać przekazanie, sprawdzić zmiany od ostatniej rewizji, wybrać zadania, utrwalić hipotezy i warunki zaliczenia. |
| 5–20 min | Uruchomić najmniejsze niezależne próby produktu i narzędzi. Zapisać stan bazowy przed optymalizacją. |
| 20–35 min | Sprawdzić pierwsze wyniki, szukać alternatywnego wyjaśnienia, wykryć blokady i dostosować zakres. |
| 35–45 min | Połączyć zmiany i przetestować je przez zwykły punkt wejścia użytkownika. |
| 45–55 min | Odtworzyć krytyczny wynik, wykonać przegląd SOLID i regresji, porównać koszt z bazą. |
| 55–60 min | Zaktualizować raporty, wpisy STALE i następne zadania. Zachować prace częściowe z instrukcją kontynuacji. |

W sesjach czasowych sprawdzać priorytety mniej więcej co 10 minut i po istotnym wyniku. Nowy defekt staje się zadaniem z reprodukcją. Zmiana przewidywania otrzymuje kolejny zapis z uzasadnieniem. Zachowujemy pierwotną metodę i wynik. Orientacyjny podział nakładu AL / narzędzia / walidacja to 40/45/15% przy rozruchu, 50/35/15% przy integracji, 65/20/15% podczas regularnej pracy i 75/10/15% po stabilizacji. Porównać go z rzeczywistym kosztem DEV-08.

**Przegląd SOLID.** Dla SRP wskazać powód zmiany i właściciela. Dla OCP pokazać miejsce dodania wariantu. Dla LSP uruchomić wspólne testy kontraktu. Dla ISP sprawdzić dostęp potrzebny obserwatorowi i wykonawcy. Dla DIP skontrolować kierunek zależności domeny względem SQLite, ConPTY i CodeGraph. Przykład kontroli z CG05 to wymiana odpowiedzi CLI na dane testowe bez zmiany reguł akceptacji. Zbędną abstrakcję uprościć.

### Punkty przejęcia pracy przez narzędzia

| Warunek | Co przejmujemy | Jak sprawdzamy i cofamy zmianę |
|---|---|---|
| Start | Ręczny rejestr i raport | Odczyt w zwykłym edytorze. |
| SG01–03 | Import, zależności i wybór następnego zadania | Porównanie ze wzorcem. Przy rozbieżności decyzję i przyczynę zapisuje prowadzący. |
| SG04 | Kontekst i przekazanie, również dla zadań SG | Próba bez rozmowy. Odtworzenie z oryginalnego zapisu. |
| SG05–06 | Dowody, aktualność i sugestie testów | Sprawdzić ręcznie krytyczne kryteria. Przy niepełnym grafie rozszerzyć testy. |
| SG07–11 | Prowadzenie AL i własnego rozwoju SoftwareGraph | Zweryfikować drugi projekt, eksport i odbudowę przed wyłączeniem ręcznego trybu pracy. |

## Ocena skuteczności

Wariant A korzysta z dokumentacji i standardowych narzędzi repozytorium. B dodaje SoftwareGraph Lite. C dodaje do B adapter CodeGraph. Dla prób odtwarzać tę samą rewizję, ustawienia modelu, narzędzia wspólne, sprzęt, limity, zadanie i budżet. Używać świeżych sesji, zmieniać kolejność i oddzielić zimny indeks od rozgrzanego. Powtórzyć bazę A po pojawieniu się kodu. Wynik dokumentacyjny IT-0001 służy wyłącznie porównaniom na tym samym wejściu.

Przed próbą ustalić oczekiwane odpowiedzi, powtórzenia, tolerancje, źródła pomiarów i koszt akceptowalny dla danego zadania. Hipoteza B dotyczy szybszej poprawnej kontynuacji. Hipoteza C dotyczy skuteczniejszego wyboru kodu i testów. Pominięcie krytycznego ograniczenia lub uznanie niewykonanego testu za zaliczony dyskwalifikuje próbę. Przy braku wiarygodnej różnicy zapisać wynik nierozstrzygnięty.

| ID | Miara | Sposób liczenia |
|---|---|---|
| DEV-01 | Koszt kontekstu | Tokeny wejścia do pierwszego poprawnego działania z uwzględnieniem odpowiedzi narzędzi. Zapisać tokenizer lub jawnie oznaczyć estymację. |
| DEV-02 | Czas rozpoczęcia | Od przekazania zadania do pierwszej poprawnej czynności ustalonej we wzorcu. Nieudaną próbę wykazać oddzielnie. |
| DEV-03 | Poprawność wznowienia | Liczba poprawnie odtworzonych faktów podzielona przez liczbę wymaganych. Oddzielnie odnotować braki krytyczne. |
| DEV-04 | Powtarzanie błędów | Liczba powtórzeń wcześniej obalonego wariantu bez nowych przesłanek na zadanie. |
| DEV-05 | Pokrycie implementacją | Unikalne wymagania z potwierdzoną implementacją względem pełnego zakresu przypiętej wersji. |
| DEV-06 | Pokrycie weryfikacją | Wymagania ze wszystkimi aktualnymi obowiązkowymi dowodami względem tego samego zakresu. Akceptację raportować osobno. |
| DEV-07 | Trafność wpływu | Precyzja i czułość względem ręcznego wzorca dla symboli i testów. Podać pominięcia i fałszywe wskazania. |
| DEV-08 | Koszt koordynacji | Minuty pracy uczestników poświęcone na plan, synchronizację i dokumentację względem sumy ich czasu pracy. |
| DEV-09 | Regresje | Liczba wcześniej przechodzących scenariuszy, które zawiodły po zmianie, względem porównywalnych ponowionych testów. |
| DEV-10 | Narzut narzędzi | Czas indeksowania i zapytań, CPU, szczyt pamięci i rozmiar danych. Podać liczbę próbek, medianę i p95. |

Brak danych oznaczyć NOT RUN z przyczyną. Dla zerowego mianownika raportować brak podstawy do obliczenia. Procent realizacji wymagań, liczba iteracji i upływ czasu opisują różne aspekty postępu.

## Zapis wyników i powrót do pracy

W pierwszej iteracji utworzyć zapis tylko dla rozpoczętych zadań. W AL wykorzystać przewidziane w specyfikacji `docs/evidence/IT-xxxx/`. W ENTAGLE zachować jego konwencje i angielski język rekordów. Oba projekty łączy ID iteracji, ścieżka artefaktu i dokładna rewizja. Wynik źródłowy przechowywać w projekcie właściciela. Jeżeli występuje wyłącznie w lokalnym pilocie, podać to w raporcie.

- `plan.md` przechowuje cel, stan wejściowy, przewidywania i testy. Późniejsze korekty dopisać z datą.
- `results.md` zawiera wykonane zadania, odwołania do logów i pomiarów, decyzje, przegląd i przekazanie. Dane surowe przechowywać z limitami rozmiaru i ochroną sekretów.
- Do pierwszego raportu punktem startowym jest karta IT-0001. Potem prowadzący aktualizuje odnośnik do ostatniego raportu na początku tego dokumentu. Przy wznowieniu sprawdzić faktyczny stan obu projektów oraz lokalne zmiany.
- Jeśli później wybierzemy katalog .tracer, przeprowadzić migrację rekordów z kontrolą ID i dowodów. Zachować jeden zapis źródłowy.

### Szablon raportu do skopiowania

~~~markdown
# IT-xxxx — cel i okres pracy

- Czas rzeczywisty, nakład uczestników, liczba zakończonych iteracji
- AL / ENTAGLE / SG / CG — zadanie, właściciel, zakres, rewizja i status
- Założenia, hipoteza, metoda, kryteria zaliczenia i odstępstwa
- Zmienione pliki, kontrakty, decyzje i identyfikatory ADR
- Próby — polecenie, środowisko, wynik, ścieżka dowodu, rewizja
- Pomiary produktu i DEV — baza, wariant, różnica, ograniczenia
- Przegląd SOLID, regresje, bezpieczeństwo, recenzent i niezależność
- Wyniki ujemne, STALE, NOT RUN, blokady oraz sposób wycofania
- Bramki AL / SG / CG / ENTAGLE — oddzielna ocena i uzasadnienie
- Przekazanie — stan roboczy, czego nie powtarzać, następny krok i test
~~~

**Zamknięcie** — zadania przechodzą przez stany z [modelu postępu](SOFTWAREGRAPH.md). Raport rozróżnia PASS, PARTIAL i BLOCKED dla każdej bramki, a dla pojedynczej próby również FAIL i NOT RUN. Cykl można zamknąć z udokumentowanym wynikiem negatywnym i decyzją o odrzuceniu wariantu. Otwarte kryterium produktu pozostaje otwarte. Jeżeli urwała się praca, zapisać PARTIAL i kontynuować pod tym samym ID. Kolejny krok wybierać spośród zadań z dostępnymi wejściami.
