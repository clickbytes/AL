# ENTAGLE SoftwareGraph — plan pilotażu w AL

Wersja 0.3 · 2026-12-18 · Propozycja robocza do weryfikacji

**Cel pilotażu** — nowy agent bez historii rozmowy ma znaleźć następne zadanie, jego źródło, ograniczenia i testy, a po przerwaniu pracy przekazać kolejnemu agentowi wystarczający kontekst. Miarą sukcesu jest poprawność kontynuacji przy ograniczonym budżecie tokenów.

## Stan i punkt startowy

[Wspólna roadmapa AL i ENTAGLE](ROADMAP.md) przypisuje SG00–SG11 oraz CG00–CG07 do iteracji IT-0001–IT-0024. Zawiera też plan pomiarów DEV, zasady przekazania pracy i [powiązanie z etapami silnika ENTAGLE](ROADMAP.md#entagle).

| Obszar | Stan na początku pilotażu |
|---|---|
| AL | [START.MD](../START.MD) zawiera specyfikację i plan R00–R11. Kod sond i pilota znajduje się w spikes oraz tools. Brak historii Git w katalogu AL. Pierwszym przypadkiem jest trwała sesja ConPTY z SESS-01 i GOV-01–03. |
| ENTAGLE | Etap koncepcji. W istniejącej roadmapie R11 obejmuje bezstratne odtworzenie C#, graf Roslyn i ocenę wpływu zmian. |
| CodeGraph | Lokalnie rozpoznano @colbymchenry/codegraph 1.6.7. Sprawdzono opcje CLI. Zgodność wyników, wydajność i koszt integracji oczekują na testy. |
| SoftwareGraph i TRACER | Zaproponowany zakres. Wszystkie etapy SG i CG mają status PLANNED. Przykłady danych i poleceń opisują projektowane zachowanie. |

**Aktualizacja po IT-0008, 2026-12-18.** Powyższa tabela zachowuje stan początkowy. [Pilot](../tools/SoftwareGraph/) działa lokalnie w AL. W [raporcie](evidence/IT-0008/results.md) są wyniki SG00–06 i [decyzja CG07](adr/CG07.md). Odczyt CLI jest opcjonalny. Nie utworzono indeksu, forka ani submodułu. Brak zmian w repozytorium ENTAGLE.

**IT-0010B.** W opisie zakresu `recursive: true` pozwala wykrywać nowe źródła również w nowych podkatalogach. Zmiana samego narzędzia może dezaktualizować przekazanie. Wcześniejsze zakresy bez flagi zachowują dawną semantykę. [Testy zakresu](evidence/IT-0010B/sg-scope/results.md) i [odczyt 287 dawnych wejść](evidence/IT-0010B/sg-scope/modern-b4.log) obejmują dwa różne warianty. [Rezerwacje plików](../tools/SoftwareGraph/Reservations/README.md) porównują deklaracje `--writes` pod jedną blokadą. Wymagają, aby każdy współpracujący autor zgłosił wszystkie planowane pliki. [Próby kolizji](evidence/IT-0010B/sg-conflicts/results.md) i [mierzenie okresu rezerwacji](evidence/IT-0010B/sg-conflicts/time-results.md) nie rozstrzygają jakości dopasowania testów SG06.

**Wznowienie.** [Procedura w README](../README.md) wybiera bieżącą wersję z lokalnego magazynu. [Próba przekazania](evidence/IT-0008C/handoff/results.md) objęła pracę bez historii rozmowy, konflikt dwóch autorów i wykrywanie zmian w kilku projektach. [Instrukcja CLI](../tools/SoftwareGraph/README.md) wyjaśnia snapshot, preview, publish i handoff. Rzeczywista jakość sugestii testów wymaga indeksu i powtórzenia wariantów A/B/C.

## AL jako miejsce badań i wdrożeń

Punktem odniesienia jest [istniejąca architektura ENTAGLE](https://github.com/clickbytes/ENTAGLE/blob/main/docs/ARCHITECTURE.md). Poniższe propozycje dotyczą zastosowania jej w programowaniu. Ewentualną zmianę wspólnego modelu opisujemy oddzielnie wraz z konsekwencjami dla ResearchGraph.

1. Wybierz problem z bieżącego etapu AL. Zapisz zachowanie bazowe, przewidywany wynik, kryterium powodzenia i sposób wycofania zmiany.
2. Porównaj warianty na tym samym zadaniu. Po minimalnej próbie sprawdź wybrany wariant w normalnym przebiegu pracy nad AL.
3. Zapisz wyniki, koszty, błędy i ograniczenia. Podejmij decyzję o utrzymaniu, poprawie albo wycofaniu rozwiązania. Zachowaj także nieudane próby.
4. Przed uogólnieniem wskaż drugi przypadek użycia i przetestuj wspólny kontrakt. Zachowanie specyficzne dla terminala pozostaje w AL. Wnioski dotyczące pracy programistycznej trafiają do SoftwareGraph.

Pierwsza próba dotyczy przekazania AL/R00 między agentami. Porównamy pracę z samym START.MD i z pakietem kontekstu SG04. Następnie sprawdzimy, czy po dodaniu CodeGraph agent trafniej wybiera kod i testy dla tej samej zmiany. Kryterium produktu pozostaje działająca sesja zgodna z SESS-01 i GOV-01–03.

### SOLID i SRP w SoftwareGraph

Stosujemy [zasady z §12.5 specyfikacji AL](../START.MD). Importer rozpoznaje wymagania, adapter CodeGraph tłumaczy wyniki analizy, mechanizm weryfikacji ocenia aktualność dowodów, a generator kontekstu wybiera informacje dla agenta. Zmiana formatu JSON CodeGraph powinna wymagać zmian w adapterze i jego testach. Reguły akceptacji zależą od kontraktu dowodu i pozostają niezależne od narzędzia analizy kodu.

W SG00 opisać odpowiedzialności i kierunek zależności. W CG05 sprawdzić podmianę adaptera na kontrolowane dane testowe oraz brak obsługi wybranej operacji. W SG06 potwierdzić, że wykrycie powiązanego testu samo w sobie nie nadaje statusu VERIFIED.

## Granice odpowiedzialności

| Komponent | Odpowiedzialność |
|---|---|
| ENTAGLE Core / ERF | Tożsamość obiektów, niezmienne rewizje, wersjonowane relacje, transakcje, snapshoty, historia i pochodzenie. Reguły domenowe trafiają do providerów EPP. |
| ResearchGraph | Hipotezy, prerejestracje, eksperymenty, obserwacje, wyniki negatywne i decyzje autora. |
| SoftwareGraph | Wymagania, kontrakty, zależności, implementacje, testy, aktualność dowodów i reguły realizacji zmian. |
| CodeGraph | Pochodny indeks symboli i relacji, wyszukiwanie kodu, analiza wpływu i wskazanie potencjalnie dotkniętych testów. |
| TRACER | Robocza nazwa klienta obsługującego plan, wybór pracy, rezerwacje, kontekst i przekazanie zadania. Decyzję o osobnym repozytorium odłożyć do wyników pilotażu. |
| AL / ModuleApps | AL uruchamia agentów, utrzymuje sesje i limity. ModuleApps może obsłużyć kompozycję i cykl życia adapterów. |
| PULSE / LINKZ | Opcjonalne integracje badań i powiązań projektów. |

RSP udostępnia zapytania i transakcje, EPP definiuje kontrakt providerów. CLI i MCP korzystają z tych samych reguł uprawnień. Minimalny pilot działa lokalnie i deterministycznie bez modelu. AI może proponować podział wymagań, relacje i wykryte sprzeczności. Propozycje zachowują oznaczenie źródła do czasu oceny.

### Wspólny rozwój z ResearchGraph

Stosujemy osobne identyfikatory etapów, np. AL/R00, ENTAGLE/R00, SG00 i CG00. Wczesny pilot przygotowuje dane i testy do ENTAGLE/R11. Oficjalne bramki wyznacza [roadmapa ENTAGLE](https://github.com/clickbytes/ENTAGLE/blob/main/docs/ROADMAP.md).

| Etapy ENTAGLE | Wspólna walidacja i praca równoległa |
|---|---|
| R00–R04 | Przygotować pary przykładów dla tożsamości, rewizji, awarii zapisu i ograniczonych zapytań. W badaniach prześledzić twierdzenie do danych, w AL wymaganie do wyniku testu. |
| R05–R06 | ResearchGraph zachowuje zgodność importu i reguły badań. SoftwareGraph testuje osobno import Markdown, plan implementacji i wynik nieudanej próby. |
| R07–R08 | Sprawdzić negocjację wersji, odmowę zapisu, pochodzenie, budżety, kursory i ujawnianie pominiętych relacji w obu profilach. |
| R09–R10 | Zweryfikować odtworzenie dokładnych bajtów z Git, raport strat, konflikty i zachowanie przy częściowym grafie. |
| R11–R12 | Porównać graf CodeGraph z Roslyn na tym samym C# i konfiguracji. Zmierzyć rzeczywistą przydatność dla AL. Zachować osobne wyniki badań i oprogramowania. |

Dla każdej zmiany formatu opisać niezmiennik, wpływ na zgodność, przykład poprawny i błędny oraz test. Wspólna obsługa wersji i dowodów pozostawia ocenę wyników badań i akceptację wydania właściwym osobom.

## Model danych

| Warstwa | Przykładowe obiekty |
|---|---|
| Specyfikacja i plan | Project, Specification, Requirement, Constraint, Feature, Milestone, Task, AcceptanceCriterion |
| Architektura | Module, Component, Service, Interface, Contract, Protocol, DataSchema, Decision |
| Kod | SourceUnit, Symbol, Type, Function, Method, Field, Parameter, Import, Reference |
| Budowanie i dostarczanie | Toolchain, Dependency, Target, Build, Artifact, Environment, Deployment, Release |
| Weryfikacja | TestCase, TestRun, Benchmark, Measurement, Evidence, Defect, Review, Risk, Limitation |
| Ciągłość pracy | Agent, Attempt, Lease, Checkpoint, Handover |

ID logiczne zachowujemy przy zmianie nazwy. Rewizja identyfikuje konkretną treść. Relacja ma kierunek, typ, zakres wersji i źródło. Graf treści dopuszcza cykle. Historia przyczynowa pozostaje acykliczna. Cykl blokujących zależności zadań wymaga diagnostyki.

Przykład minimalnego rekordu wymiany dla AL. Identyfikator zadania jest proponowany. SESS-01 jest kryterium testowym. Wynik powstanie po uruchomieniu testu.

~~~json
{
  "id": "AL/task/R00-session",
  "kind": "Task",
  "status": "PLANNED",
  "source": { "path": "START.MD", "section": "13/R00", "item": 4 },
  "requires": ["AL/criterion/SESS-01", "AL/criterion/GOV-01", "AL/criterion/GOV-02", "AL/criterion/GOV-03"],
  "constraints": ["win-x64", "ConPTY", "Job Object"],
  "evidence": []
}
~~~

Importer dopisuje identyfikator snapshotu, zakres bajtów, nagłówek i skrót fragmentu. Zachowuje źródłowy tekst. Ponowny import tego samego wejścia ma dać te same rekordy. Zmiana numeru wiersza nie tworzy nowego wymagania. Przy zmianie treści importer pokazuje różnicę i zależności do przeglądu. Brakujący cel relacji, duplikaty ID, usunięcia i niejednoznaczne dopasowania trafiają do raportu.

| Relacja | Kierunek i sens |
|---|---|
| requires / depends_on / blocks | Zadanie wymaga kryterium, zależy od zadania albo blokuje inną pracę. |
| implements / justified_by | Implementacja realizuje wymaganie i odwołuje się do decyzji. |
| verifies / produces | Test sprawdza kryterium, uruchomienie wytwarza dowód. |
| affects / supersedes / derived_from | Zmiana może wpłynąć na obiekt, rewizja zastępuje wcześniejszą, analiza pochodzi ze źródła. |
| split_from / merged_from | Podział lub połączenie symboli zachowuje pochodzenie. |

## Języki, frameworki i granice procesów

Każdy provider deklaruje obsługiwane operacje, wersję, język i ograniczenia. Poziom raportujemy osobno dla każdego obszaru projektu.

| Poziom | Dostępna informacja | Kandydat źródła |
|---|---|---|
| L0 | Pliki, bajty, hashe, ścieżki | System plików, Git |
| L1 | Projekty, pakiety, cele i konfiguracje | MSBuild, Cargo, npm, pyproject.toml, CMake |
| L2 | Struktura składniowa | Parser języka, Tree-sitter |
| L3 | Referencje, wywołania, typy w obsługiwanym zakresie | CodeGraph, LSP, kompilator |
| L4 | Wiązania zależne od języka lub frameworka | Roslyn, rust-analyzer, TypeScript, Clang, provider ModuleApps |
| L5 | Zachowanie w konkretnym uruchomieniu | Testy, tracing, profiling |

Wspólny Symbol przechowuje rodzaj ogólny, nativeKind, język, nazwę kwalifikowaną, sygnaturę, źródło i rozszerzenia providera. Zachować różnice między C# interface, Rust trait i Python Protocol. Dla C# sprawdzić klasy częściowe, przeciążenia i warunkową kompilację. Dla Rust uwzględnić cechy kompilacji, dla Python dynamiczne importy, dla TypeScript aliasy i granice pakietów. Brak obsługi oznaczać jako nieznany zakres.

Kolejność rozbudowy wynika z luk wykazanych w pomiarach. Najpierw C# i ModuleApps (komenda → handler → moduł → worker). Następnie Rust, Python i TypeScript. Osobne analizatory mogą łączyć P/Invoke z C ABI, klientów z OpenAPI, modele z JSON Schema lub Protobuf, zdarzenia z IPC oraz konfiguracje z SQL, CLI, MCP i wdrożeniami. Przypadek wzorcowy to zmiana kontraktu SessionInfo w C# i identyfikacja dotkniętych klientów w innych językach.

Relacje oznaczamy jako declared, parsed, resolved, observed, inferred lub ai_proposed. Potwierdzenie recenzenta zapisujemy osobno. Zachowujemy wersję analizatora, konfigurację, platformę, rewizję źródła i ograniczenia. Przy zmianie nazwy wykorzystujemy mapowanie refaktoryzacji, historię Git i podobieństwo strukturalne. Niejednoznaczny wynik wymaga rozstrzygnięcia.

## CodeGraph jako pierwszy adapter

Pierwszy wariant korzysta z osobnego procesu CLI i odpowiedzi JSON. W trybie odczytu adapter sprawdza obecność indeksu i jego aktualność. Utworzenie nowego indeksu jest decyzją użytkownika. Synchronizacja dotyczy istniejącego, nieaktualnego indeksu. Dla projektu bez indeksu dostępne pozostają wymagania i plan. Błąd narzędzia, nieobsługiwana operacja, pusty wynik i niepełny graf otrzymują odrębne statusy.

~~~text
codegraph status --json
codegraph query SessionBroker --json
codegraph context "session reattach" --format json
codegraph impact SessionBroker --json
codegraph affected --stdin --cross-tier --json
~~~

To przykłady składni z pomocy wersji 1.6.7. Ostatnie polecenie pobiera ścieżki ze standardowego wejścia. Dla explore, node, callers i callees zbadać rzeczywiste formaty odpowiedzi. Wyników tekstowych przeznaczonych dla człowieka nie traktować jako stabilnego kontraktu serializacji.

### Federacja i odtwarzalność

CodeGraph utrzymuje bieżący indeks. SoftwareGraph przechowuje powiązania domenowe z odwołaniem do repozytorium, wersji narzędzia, snapshotu źródła, ścieżki, zakresu i sygnatury symbolu. Lokalny identyfikator węzła jest wskazówką w obrębie danego indeksu. Dla dowodu zapisać dokładne wejścia, zakres zapytania, wersje i wynik lub jego weryfikowalną referencję. Przy rozbieżności indeksu z żądaną rewizją zwrócić ograniczenie albo odtworzyć odpowiednią wersję w izolowanym środowisku.

Zmiana treści metody wymaga sprawdzenia jej zależności i testów. Zmiana kontraktu publicznego wymaga także przeglądu konsumentów i dokumentacji. Zmiana toolchainu może unieważnić szerszą analizę. Przy niepełnym grafie rozszerzamy zestaw testów. Lista affected jest wskazówką do wyboru testów. O wyniku decyduje ich wykonanie.

### Audyt CG00–CG07

| ID | Praca | Warunek zakończenia |
|---|---|---|
| CG00 | Prześledzić architekturę, wydanie, licencję i zależności. | Znane pochodzenie paczki, rewizja lub jawna luka, ścieżka zapytania i warunki dystrybucji. |
| CG01 | Zmapować parsery i języki na L0–L5. | Macierz możliwości z krótkimi przykładami i przypadkami pominiętymi. |
| CG02 | Zbadać schemat indeksu, identyfikatory i cykl życia. | Porównanie po zmianie nazwy, przeniesieniu, usunięciu i przebudowie na danych testowych. |
| CG03 | Porównać CLI JSON, MCP i publiczne API biblioteki. | Próbki odpowiedzi, błędów, limitów i negocjacji wersji. |
| CG04 | Sprawdzić eksport pełny i przyrostowy. | Zmierzone koszty, obsługa usunięć i wykrycie przerwanej aktualizacji. Udokumentować brakujące możliwości. |
| CG05 | Zbudować minimalny adapter tylko do odczytu. | Przejście od zadania do symbolu, wpływu i sugerowanych testów. Obsłużone timeout, wadliwy JSON i niezgodna rewizja. |
| CG06 | Porównać adapter z ręcznie opisanym wzorcem i Roslyn dla C#. | Wyniki poprawności, czasu, CPU, pamięci i kosztu kontekstu wraz z błędami. |
| CG07 | Zapisać ADR dotyczący dystrybucji i utrzymania. | Wybrany wariant, uzasadnienie na podstawie CG00–06, zakres aktualizacji i sposób wycofania. |

### Fork, submodule i dystrybucja

| Wariant | Kiedy go wybrać |
|---|---|
| Przypięta paczka CLI | Publiczny interfejs spełnia wymagania poprawności i kosztu. Punkt startowy. |
| MCP | Agent potrzebuje interaktywnych zapytań z kontrolą zakresu. |
| Submodule upstream | Potrzebny powtarzalny build ze źródeł bez własnych zmian. |
| Fork | Udokumentowana luka wymaga trwałej zmiany kodu. Najpierw ocenić możliwość małej poprawki upstream. |
| Fork jako submodule | Potrzebujemy zarówno modyfikacji, jak i kompilacji konkretnego commitu wraz z projektem. |

Kandydat do rozważenia w CG07 to colbymchenry/codegraph → clickbytes/codegraph → external/codegraph w ENTAGLE. Fork określa miejsce utrzymania zmian. Submodule przypina rewizję źródeł. Przed dystrybucją sprawdzić licencje zależności i zachować wymagane informacje MIT. Dla każdej aktualizacji zapisać commit, wersję narzędzi, zestaw własnych poprawek, wynik testów zgodności i ostatnią działającą wersję.

Potencjalne rozszerzenia po audycie obejmują eksport JSONL, strumień zmian z numerem rewizji i usunięciami, mapowanie symboli po refaktoryzacji oraz analizę ModuleApps. Każda propozycja wymaga reprodukcji luki. Zmiany w upstream i utworzenie forka są osobnymi operacjami.

## Praca agenta i śledzenie postępu

Przebieg zadania to PLANNED → READY → IN_PROGRESS → IMPLEMENTED → VERIFIED → ACCEPTED. Stan READY wymaga rozwiązanych zależności i jawnych kryteriów. VERIFIED wymaga aktualnych wyników dla wszystkich obowiązkowych kryteriów. ACCEPTED wymaga decyzji zgodnej z polityką projektu. Dodatkowe stany to BLOCKED, PARTIAL, FAILED, DEFERRED i CANCELLED. Wynik NOT RUN zawiera przyczynę.

Każdy dowód wiąże rewizję wymagania, kod, test, środowisko, polecenie, wynik i artefakt. Zmiana istotnego wejścia oznacza dowód jako STALE w bieżącym widoku i kieruje wymaganie do ponownej weryfikacji. Historyczny wynik pozostaje dostępny. Powtórzyć test także po zmianie kryterium przy identycznym kodzie.

Raport pokazuje oddzielnie liczbę wymagań z implementacją, aktualną weryfikacją i akceptacją względem całego zakresu przypiętej wersji. Jedno wymaganie liczymy raz. Podać także blokady, krytyczne braki, zmiany zakresu i nieaktualne dowody. Wagi można włączyć po ich jawnym zdefiniowaniu. Otwarta krytyczna bramka blokuje wydanie niezależnie od procentu.

### Kontekst i przekazanie zadania

1. Wybierz dostępne zadanie na podstawie zależności, priorytetów i rezerwacji. Zapisz cel, punkt odniesienia, ścieżki, ograniczenia i plan weryfikacji.
2. Pobierz wycinek grafu z przypiętą rewizją. Profile orientation, planning, implementation, debugging, review, resume i release mają różne priorytety. Dla każdej odpowiedzi podaj źródła, koszty, pominięte dane i kursor do rozszerzenia.
3. Zapisuj próby, także nieudane, z przyczyną, wynikiem i warunkami sensownego powtórzenia. Rejestruj decyzje oraz ich uzasadnienie.
4. Po zmianie sprawdź wpływ, uruchom testy i zapisz dowody. Audyt wykrywa osierocone wymagania, niespełnione zależności, brakujące testy, przeterminowane dowody i konflikty zakresów.
5. Przy przekazaniu zapisz stan, rewizję bazową, niezapisane zmiany, zmienione pliki, wyniki, blokady, następny krok i odnośniki do prób. Nowy agent porównuje zapis z aktualnym stanem przed kontynuacją.

Przykładowy budżet 6000 tokenów obejmuje wymagania 600, decyzje 500, stan 300, kod 2500, zależności 800, testy 700 i próby 600. To hipoteza do pomiaru. Jeśli brakuje miejsca na krytyczne ograniczenie, zgłosić niepełność i wskazać sposób pobrania reszty. Przesyłanie samych różnic wymaga potwierdzenia wersji bazowej przez klienta.

### Wielu agentów

Jeden koordynator przydziela czasowe rezerwacje z identyfikatorem właściciela, wersją i zakresem. Sprawdza zależności, współdzielone pliki i kontrakty. Po wygaśnięciu rezerwacji stary klient traci prawo do zapisu wyniku jako bieżącego. Test równoczesnego przejęcia zadania musi dać jednego właściciela. Osobne worktrees izolują zmiany. Integrator weryfikuje konfliktujące kontrakty, kolejność scalania i testy po integracji. Dla istotnych zmian zapisać osobny przegląd i jego zakres.

Projektowany interfejs CLI poniżej. Nazwa klienta i końcowa składnia pozostają otwarte.

~~~text
entagle import START.MD
entagle progress --milestone AL/R00
entagle next --parallel 3
entagle claim AL/task/R00-session
entagle context AL/task/R00-session --profile implementation --budget 6000
entagle impact AL/criterion/SESS-01
entagle verify --affected
entagle audit
entagle checkpoint
entagle resume
~~~

MCP powinien eksponować odpowiedniki odczytu stanu, wyboru pracy, kontekstu, analizy wpływu i blokad. Osobne uprawnienia dotyczą rezerwacji, aktualizacji postępu, decyzji, dowodów i przekazania. Dane importowane z dokumentów i wyjść narzędzi traktować jako treść. Uruchamianie testów ograniczyć do zdefiniowanych operacji projektu. Pomijać sekrety i prywatne transkrypcje w pakietach kontekstu.

## Kolejność wdrażania

**Pilot Lite** — lokalne rekordy Markdown i JSON w katalogu roboczym projektu, wersjonowane przez Git tam, gdzie jest dostępny. Odbudowywalny indeks SQLite. Minimalny zestaw obejmuje wymagania, zadania, decyzje, próby, dowody i przekazania. Do rozważenia CLI C# / .NET 10 Native AOT. CodeGraph działa jako osobny proces. Sprawdzić biblioteki natywne w opublikowanym artefakcie.

**Przejście na ERF** — wyeksportować rekordy, zaimportować do osobnego magazynu, porównać ID, rewizje, relacje, bajty źródeł, wyniki zapytań i raport strat. Przełączyć zapis po pozytywnym teście odtworzenia. Zachować punkt powrotu. Unikać dwóch niezależnych źródeł prawdy.

| ID | Zakres | Kryterium odbioru |
|---|---|---|
| SG00 | Model logiczny i wzorce | Uzgodnione ID, relacje, poprawny i błędny przykład AL oraz porównanie z ResearchGraph. |
| SG01 | Import START.MD | Wszystkie etapy R00–R11 i identyfikatory kryteriów z §14.2 mają źródła. Ponowny import jest idempotentny. |
| SG02 | Plan i zależności | Raport blokad, cykli, brakujących powiązań i następnego zadania zgodny ze wzorcem. |
| SG03 | Git i indeks plików | Zachowane bajty, rozpoznane zmiany i poprawna obsługa katalogu bez Git. |
| SG04 | Kontekst i resume | Nowy agent odtwarza cel, ograniczenia, stan i kolejny test bez historii rozmowy. |
| SG05 | Dowody i postęp | Zmiana wymagania unieważnia aktualność wskazanego wyniku. Brak testu nie daje VERIFIED. |
| SG06 | Adapter CodeGraph | CG05–07 dostarczają wyniki i ADR. Można przejść od wymagania do kodu i testów oraz wykryć nieaktualny indeks. |
| SG07 | C#, MSBuild, ModuleApps | Bezstratne źródła, porównanie z Roslyn i prześledzenie komendy do handlera. |
| SG08 | Rust, Python, TypeScript | Macierz możliwości oraz testy niepełnej analizy dla każdego języka. |
| SG09 | Kontrakty między językami | Zmiana schematu wskazuje konsumentów i testy w dwóch językach. |
| SG10 | Runtime i wdrożenia | Można przejść od artefaktu do źródeł, konfiguracji i wyników wykonania. |
| SG11 | Historia semantyczna | Zmiana nazwy, przeniesienie, podział i scalenie zachowują sprawdzalne pochodzenie. |

SG00–02 można prowadzić równolegle z CG00–04. Dla CG05 przygotować mały, osobny przykład kodu z ręcznie opisanym grafem. Po SG04 użyć pilota do prowadzenia własnego rozwoju. AL/R00 może ruszyć niezależnie od gotowości ERF, TRACER i CodeGraph.

## Protokół oceny pilotażu

Przed pierwszym pomiarem zapisać wersje, środowisko, zestaw pytań, oczekiwane odpowiedzi, liczbę powtórzeń, tokenizer i progi akceptacji. Porównać pracę z samym START.MD, z SoftwareGraph Lite oraz po dodaniu kodu z adapterem CodeGraph na tym samym wejściu. Zachować surowe wyniki i odnotować zakres niezależnej recenzji.

| Próba | Oczekiwany wynik |
|---|---|
| Nowy agent bez historii | Rozpoznaje wersję i bramkę, odtwarza zweryfikowane dowody, rozróżnia awarię klienta i właściciela, wskazuje ograniczenia i następny krok. |
| Ponowny import po zmianie SESS-01 | Zachowane ID, nowa rewizja, wskazane powiązane zadania i dowody do przeglądu. |
| Przerwana praca | Agent rozróżnia nieudaną próbę, czynność niewykonaną i wynik pozytywny. Wskazuje następny test. |
| Nieaktualny indeks lub brak providera | Dostępna część projektowa. Odpowiedź wskazuje brak pokrycia kodu. |
| Zmiana kontraktu | Porównać wykryte zależności i testy z ręcznym wzorcem, osobno policzyć pominięcia i fałszywe wskazania. |
| Konflikt zapisu | Odrzucenie starej rewizji, brak utraty poprzedniego wyniku, jawny konflikt do rozwiązania. |

Mierzyć poprawność odpowiedzi, liczbę pominiętych ograniczeń, czas do pierwszego poprawnego działania, zużycie tokenów, medianę i p95 czasu zapytań, koszt pełnego i przyrostowego indeksowania, CPU, szczyt pamięci i rozmiar indeksu. Wyników z syntetycznego przykładu nie przenosić automatycznie na duże repozytoria.

## Źródła i decyzje otwarte

- [ENTAGLE](https://github.com/clickbytes/ENTAGLE), [architektura](https://github.com/clickbytes/ENTAGLE/blob/main/docs/ARCHITECTURE.md), [ResearchGraph](https://github.com/clickbytes/ENTAGLE/blob/main/docs/RESEARCHGRAPH.md) i [reguły projektu](https://github.com/clickbytes/ENTAGLE/blob/main/AGENTS.md). Przy przenoszeniu do ENTAGLE przygotować angielskie rekordy projektu.
- [CodeGraph upstream](https://github.com/colbymchenry/codegraph) i [licencja](https://github.com/colbymchenry/codegraph/blob/main/LICENSE). Do audytu przypiąć konkretne rewizje.
- Otwarte pozostają dystrybucja CodeGraph, zakres własnych providerów, implementacja klienta TRACER, format roboczych rekordów i próg przejścia z Lite na ERF. Każdą decyzję powiązać z wynikami prób i kosztem utrzymania.
