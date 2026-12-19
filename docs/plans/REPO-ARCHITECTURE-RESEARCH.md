# AL — gdzie wprowadzić MVVM i w jakiej kolejności rozdzielać kod

Stan roboczy z 19.12.2026, Windows x64, SDK 10.0.403, Avalonia 11.3.8. To wyniki prób na lokalnych źródłach wraz z wcześniejszymi zmianami. Eksperymenty wykonywaliśmy na kopiach. Propozycje nie zmieniają jeszcze aplikacji.

**Rekomendacja.** Zachować [drzewo](REPO-TREE.md) jako mapę funkcji. W pierwszej zmianie ochronić zapis preferencji, w drugiej wydzielić stan jednej funkcji. W Session Managerze wystarczy na dziś lokalny stan prezentacji w C#. Do biblioteki MVVM warto wrócić przy wprowadzaniu filtrowania, zaznaczenia i zależnych poleceń. Renderer pozostaje kontrolką, a za zgodność operacji z bieżącym stanem procesu odpowiadają kontroler i host. Wydzielenie projektu Core można prowadzić osobno od Desktop. Fizyczne przenosiny całych projektów wymagają przygotowania publikacji.

| Pytanie | Co sprawdziliśmy | Wniosek |
|---|---|---|
| Czy wystarczy zmienić nazwy 29 części okna? | 623 z 802 odwołań między częściami przekroczyłyby granice folderów funkcji. | Najpierw zdecydować, kto może zmieniać stan. |
| Czy błąd ustawień uzasadnia bibliotekę MVVM? | W macierzy nieaktualnych widoków obecny kod dał 16/128 poprawnych wyników. Oba warianty poprawki dały 128/128, także po powtórzeniu. | Zmienić kontrakt zapisu. Toolkit jest wykonalny, jego przydatność ocenić na bogatszym formularzu. [Próby Desktop](REPO-DESKTOP-STUDY.md) |
| Czy wybór ostatniej sesji jest deterministyczny między katalogami? | Przy zadanym czasie pliku 9 s jeden katalog zwrócił 10 s i aplikacja wybrała A, drugi zwrócił 9 s i wybrała B. Wariant z czasem wewnątrz pliku wybrał dwa razy B. | Wydzielić regułę wyboru ostatniego workspace. [Próba startu](../evidence/REPO-ARCHITECTURE/results.md#wybór-workspace-przy-starcie) |
| Czy Core wymaga publicznego API lub ModuleApps? | Trzy pliki kompozycji w osobnym projekcie, samodzielny test kompozycji i udany standardowy przebieg R01. Powtórki wykazały problem z testem przeciążenia w obu układach. Rozszerzony R01 przeszedł dopiero z dwiema grupami klientów w tym teście. | Granica jest obiecująca. Odbiór wymaga osobnego sprawdzenia przeciążenia. [Wyniki i reprodukcja](../evidence/REPO-ARCHITECTURE/results.md) |
| Czy można wykonać CSV jednym ruchem? | Po odwzorowaniu R02 zadziałały 4 z 21 referencji i zniknęło 14 oczekiwanych katalogów wejściowych. Naprawa referencji odtworzyła 21/21, a klucz hosta nadal się zmienił. | Rozdzielić nawigację, wejścia publikacji i zgodność hosta. [Próba migracji](REPO-RUNTIME-STUDY.md) |

## 1. Co łączy 35 plików TerminalWindow

[Analiza Roslyn](../evidence/REPO-ARCHITECTURE/partial-coupling.cs) rozwiązuje nazwy do symboli bieżącej klasy. Liczy raz użycie nazwy danego rodzaju z jednej części do innej części deklarującej symbol. Dwadzieścia wywołań tej samej metody w jednym pliku daje jedno odwołanie. Przeciążenia o tej samej nazwie w jednym pliku są zgrupowane. Wywołania, przekazanie metody jako delegata i odczyt przez inne okno też tworzą zależność. To odwołania statyczne w obrębie jednej klasy. Cykle w tym pomiarze nie dowodzą rekurencji ani cykli projektów .NET.

Dla każdego pliku z [mapy CSV](REPO-TREE-MAP.csv) obszarem jest pierwszy katalog pod docelowym `AL.Desktop`. Porównaliśmy cztery warianty na tym samym zbiorze 35 części. W grupie silnie spójnej można przejść po skierowanych odwołaniach z każdego pliku do każdego innego.

| Co liczymy | Odwołania | Przez granicę obszaru | Skierowane pary plików | Największa grupa silnie spójna |
|---|---:|---:|---:|---:|
| Wszystkie rozpoznane symbole | 802 | 623 | 286 | 35 |
| Po usunięciu ośmiu wspólnych pędzli | 705 | 535 | 275 | 35 |
| Tylko metody | 335 | 241 | 188 | 34 |
| Tylko pola | 410 | 335 | 181 | 18 |

Przeniesienie kolorów do `WindowTheme` uporządkuje widoki, ale największy cykl pozostanie tej samej wielkości. Z `controller` korzysta 29 innych plików, z `closing` 23, z `tools` 18, z `tabs` 15, z `panes` 13. Podanie całego okna przez konstruktor odtworzyłoby istniejący dostęp do stanu. [Pełna lista odwołań](../evidence/REPO-ARCHITECTURE/edges.csv) · [Wyniki per plik](../evidence/REPO-ARCHITECTURE/coupling.csv)

| Część | Korzysta z niej plików | Sama sięga do plików | Odwołania wychodzące | Co zrobić |
|---|---:|---:|---:|---|
| Dialogs | 10 | 1 | 1 | Zachować mały adapter do AlDialogHost, fokus i Esc w widoku. |
| AlcShortcuts / Profiles | 3 / 6 | 3 / 3 | 7 / 7 | Po naprawie magazynu wydzielić wybór wartości i zapis. |
| Settings | 9 | 9 | 22 | Zacząć od jednej intencji zmiany stopki. |
| Manager | 4 | 9 | 21 | Wydzielić stan odświeżania, listę i błąd, zostawić budowę dialogu. |
| ScreenMoves | 1 | 9 | 31 | Jeden inicjator, ale aż 17 zależności od pól. Najpierw próby awarii. |
| Panes | 25 | 9 | 26 | Najpierw ograniczyć dostęp do kolekcji i aktywnego panelu. |
| Snapshots / Layout | 20 / 19 | 16 / 17 | 46 / 48 | Oddzielić przechwytywanie danych od układania kontrolek i odtwarzania. |
| Commands | 11 | 26 | 89 | Wydzielać dostawców poleceń po jednej funkcji. |

**Kryterium poprawy.** Nowa klasa nie przyjmuje `TerminalWindow`, o ile nie jest adapterem Avalonia. Zmiana decyzji o zapisie, dostępności akcji lub obsłudze spóźnionego wyniku powinna dać się sprawdzić bez okna. Po wydzieleniu trzeba też sprawdzić zależności nowych klas. Sam licznik odniesień wewnątrz partial spadnie nawet po mechanicznym przeniesieniu metody do klasy operującej na całym oknie.

## 2. Kto jest właścicielem stanu

| Zakres życia | Właściciel | Co może zmieniać | Czego unikać |
|---|---|---|---|
| Profil użytkownika, wiele procesów | DesktopPreferencesStore | Odczyt i walidacja najnowszego dokumentu pod blokadą, modyfikacja wskazanego pola, podmiana pliku | Zapisywanie kopii wszystkich kontrolek, automatyczny reset po błędzie odczytu |
| Proces Desktop | Punkt kompozycji aplikacji i rozsyłanie zatwierdzonych preferencji | Powiadamianie otwartych okien danego profilu, odpięcie przy zamknięciu | Globalne zdarzenie ze stałą referencją do widoku, rozszerzenie filtra nawigacji na ukryte okna |
| Pełna sesja użytkownika | WorkspaceContext identyfikowany przez WorkspaceId | Nazwa, migawka okien tego workspace, zapis przez kolejkę dla ID | Utożsamianie obiektu kontekstu lub PID z pełną sesją |
| Okno | TerminalWindow i lokalny stan nawigacji | Zaznaczenie ekranu, fokus, dialogi i ich czas życia | Wspólny globalny aktywny panel dla wszystkich okien |
| Ekran i panel | Drzewo układu, identyfikatory widoków, przypisania paneli | Proporcje, położenie, aktywny panel i odniesienie do terminala | Kopiowanie procesu przy duplikacji widoku |
| Połączenie z terminalem | SessionController i AttachmentState | Generacja hosta, aktywacja, sprawdzenie celu, serializacja operacji | Uprawnienie wyliczone kiedyś przez przycisk |
| Proces powłoki po stronie hosta | OwnedSession | Bieżący klient z prawem zapisu i epoka, sprawdzane przy wykonaniu | Przyznawanie prawa w modelu widoku |
| Pojedynczy widok terminala | TerminalView, TerminalPainter, PaneFooter | Klatka, zaznaczenie, współrzędne, próbka CPU i krótkie komunikaty | Model MVVM każdej komórki i aktualizacja listy sesji z każdą klatką |

Przykład z [istniejącej próby P3](../../src/AL.Desktop/PaneWorkspaceProbe.Screens.cs#L183) daje właściwy test modelu. Po odtworzeniu pięć widoków przedstawia cztery procesy. Każda grupa widoków tego samego terminala ma dokładnie jednego piszącego, jeżeli terminal jest wolny do przejęcia. Identyfikator widoku, identyfikator terminala, PID i ID workspace pełnią osobne funkcje. Zajęty terminal może pozostawić wszystkie lokalne widoki w trybie obserwacji. P3 jest kotwicą przyszłego odbioru, w tej analizie nie uruchamialiśmy ponownie całego scenariusza.

## 3. Dobór wzorca do konkretnego przepływu

### Preferencje i Session Manager

Dla stopki wybrać zdarzenie `SetVisibility(field, visible)` i wynik zapisu. Przy braku dokumentu utworzyć domyślną v1. Dla uszkodzonej lub nowszej wersji odmówić zapisu i zachować oryginał. Po udanej podmianie okna przyjmują zatwierdzoną maskę. Awaria cofa stan widoku i daje możliwość ponowienia. Pozostałe procesy nie otrzymują lokalnego powiadomienia. Jeżeli potrzebne będzie odświeżanie między procesami, ponownie odczytać dokument przy aktywacji i rozstrzygnąć konflikt z lokalnym szkicem. Szczegóły S1–S4 w [badaniu Desktop](REPO-DESKTOP-STUDY.md).

W [ShowManagerAsync](../../src/AL.Desktop/TerminalWindow.Manager.cs#L19) już można podstawić funkcję listowania hostów. W [porównaniu czterech wariantów](REPO-DESKTOP-STUDY.md#session-manager) ochronę przed aktualizacją zamkniętego dialogu dał już warunek w widoku. Wraz z rozwojem funkcji model może udostępniać listę, wybór, stan wczytywania, komunikat i dostępność akcji. Widok zarządza dialogiem, tabulatorem i fokusem. Operacja połączenia ponownie sprawdza aktualny host. Rozdzielić preferencję startu workspace od ustawień wyglądu.

| Zdarzenie | Reguła do przetestowania bez Avalonia |
|---|---|
| Otwarcie i odświeżenie | Nadać numer odczytowi. Gdy możliwe są dwa odczyty, przyjąć tylko najnowszy. |
| Starszy odczyt kończy się po nowszym | Pominąć jego listę, błąd i zakończenie wskaźnika ładowania. |
| Zaznaczony host znika | Usunąć wybór, nie przełączać po indeksie na sąsiedni wiersz. |
| Użytkownik klika po zmianie hosta | Sprawdzić docelową instalację przed połączeniem, przedstawić powód odmowy. |
| Zamknięcie dialogu podczas odczytu | Unieważnić próbę, odpiąć obserwatorów, nie wyświetlać wyniku w następnym dialogu. |

Zachować C# przy składaniu widoków. [Avalonia dopuszcza łączenie MVVM z logiką widoku](https://docs.avaloniaui.net/docs/fundamentals/code-behind). [Generowane polecenia](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/generators/relaycommand) mają sens, jeśli usuwają ręczne odświeżanie wielu zależnych właściwości i dają pojedynczą ścieżkę aktualizacji. Przy AXAML wymagać `x:DataType` i kompilowanych wiązań oraz uruchomienia opublikowanego EXE. [Kompilacja XAML](https://docs.avaloniaui.net/docs/xaml/compilation) · [Avalonia Native AOT](https://docs.avaloniaui.net/docs/deployment/native-aot/)

### Zapis i odtworzenie workspace

[WorkspaceContext.Capture](../../src/AL.Desktop/WorkspaceContext.cs) wybiera inne niezamykane okna po ID i dołącza inicjatora także przy ostatnim zapisie. Okno w trakcie zmiany układu blokuje częściową migawkę. [WorkspaceSaveQueue](../../src/AL.Desktop/WorkspaceSaveQueue.cs) porządkuje zapisy dla jednego ID w procesie. Błąd trafia do właściwego wywołującego, następny zapis może się udać. Nie tworzyć osobnej kolejki per okno. [Testy](../../tests/Unit/AL.Desktop.Tests/WorkspaceContextChecks.cs) obejmują dwa różne obiekty tego samego workspace oraz niezależną kolejkę B. Pozostaje osobne pytanie o dwóch piszących z różnych procesów. [Testy katalogu](../../tests/Unit/AL.Workspaces.Tests/WorkspaceCatalogChecks.cs#L50) potwierdzają kolejność według czasu utworzenia mimo odwrotnej kolejności 11 zapisów. Dla równych czasów rozstrzyga ID migawki. Ostatnie zamknięte okno może nadpisać wybór przez osobny plik.

**Przy starcie** wydzielić funkcję `ChooseStartupWorkspace` z danymi wejściowymi obejmującymi ustawienie automatycznego startu, ostatni identyfikator z katalogu, czas migawki, znacznik ostatniego okna i zgodność układu. Wyniki powinny odróżniać wyłączony start, brak historii, wznowienie oraz sprawę wymagającą odzyskania. Gdy B ma starszą poprawną migawkę, obecny magazyn ją odczyta. Gdy B ma tylko niezgodną wersję, program może wybrać B bez dostępnego układu mimo poprawnego A. Wtedy zaproponować użytkownikowi przejście do A lub do historii B. Automatyczne otwarcie innego projektu mogłoby skierować pracę do niewłaściwego środowiska. [Próba z rzeczywistym plikiem SQLite](../evidence/REPO-ARCHITECTURE/results.md#wybór-workspace-przy-starcie)

[OpenCatalogEntryAsync](../../src/AL.Desktop/TerminalWindow.Catalog.cs#L57) sprawdza obecność już otwartego okna także po oczekiwaniu na bazę i plan. [WorkspaceRestoreCoordinator](../../src/AL.Desktop/WorkspaceRestoreCoordinator.cs) blokuje równoległe pełne wznowienia tego samego ID, przygotowuje wszystkie okna, następnie podłącza obserwatorów i kończy wznowienie. W razie błędu zamyka okna utworzone przez daną próbę. Dopiero potem katalog próbuje `ClaimIfFreeAsync`, zaczynając w każdym oknie od aktywnego panelu. Sprawdzić osobno dwa okna z tym samym terminalem, bo priorytet w jednym oknie nie wyznacza globalnego pierwszeństwa. [SessionController](../../src/AL.Desktop/SessionController.cs#L164) rozróżnia zajęcie wolnego terminala i jawne przejęcie. [OwnedSession](../../src/AL.SessionHost/OwnedSession.cs#L77) sprawdza klienta i epokę, a `SessionTarget` wiąże lokalną akcję również z aktywacją. Żaden wynik wyświetlony w palecie nie zastępuje tych kontroli.

### Przenoszenie ekranu

[MoveScreenAsync](../../src/AL.Desktop/TerminalWindow.ScreenMoves.cs#L28) ma inny punkt zatwierdzenia niż odtworzenie. Po imporcie weryfikuje źródło, odłącza zwykły terminal, usuwa widok i jego przypisania, ustawia `committed`, a potem zwalnia panele i przywraca fokus. Tu przyda się jawna sekwencja operacji z kompensacją. Wyjątki po zatwierdzeniu wymagają dokończenia operacji lub ponownego zbudowania widoku. Automatyczne usunięcie celu w tym momencie grozi utratą jedynego widoku.

| Miejsce wstrzyknięcia awarii | Oczekiwany wynik |
|---|---|
| Brak terminala podczas planowania | Źródło pozostaje dostępne, brak nowej powłoki. |
| Zamknięcie celu podczas importu | Wycofać wyłącznie zawartość utworzoną przez próbę. Inne ekrany istniejącego celu zostają. |
| Zmiana źródła podczas oczekiwania na odłączenie | Ponownie sprawdzić tożsamość i stan po oczekiwaniu. Obecny kod sprawdza układ przed odłączeniem. Test powinien ustalić, czy blokada operacji wystarcza. |
| Błąd zwalniania paneli po ustawieniu committed | Zachować cel. Odróżnić zakończone przeniesienie z błędem porządkowania od nieudanego importu. |
| Powrót do poprzedniego okna | Zachować ID, podział, nazwy, fokus i PID z [P3](../../src/AL.Desktop/PaneWorkspaceProbe.Screens.cs#L141). Sprawdzić piszącego niezależnie od fokusu. |

### Pozostałe moduły

- **Commands.** [Commands()](../../src/AL.Desktop/TerminalWindow.Commands.cs) składa istniejące `WorkspaceCommand`. Wzorem [ScreenMoveCommands](../../src/AL.Desktop/TerminalWindow.ScreenMoves.cs#L12) każda funkcja dostarcza własną grupę. Paleta, menu i skrót wywołują tę samą operację. Przed jej wykonaniem powtórzyć sprawdzenie celu. Zacząć od skrótów lub profili. Nie wprowadzać pośrednika dla każdej metody.
- **Terminal.** Zachować strumień klatek i kolejność wejścia. Skrócone dane do statusu oddzielić od malowania. W próbie wydajności odtwarzać ten sam strumień, wymiary, DPI, bufor przewijania i liczbę paneli. Mierzyć osobno czas wyjścia procesu, dostarczenia klatki, malowania, czas reakcji wejścia p50/p95 i alokacje. [Rysowanie w Avalonia](https://docs.avaloniaui.net/docs/graphics-animation/custom-rendering) · [Wątek UI](https://docs.avaloniaui.net/docs/app-development/threading) · [Podział komponentów Windows Terminal](https://github.com/microsoft/terminal/blob/main/doc/ORGANIZATION.md)
- **Workspaces.** Zachować model, planowanie i SQLite w jednym projekcie. [ResumeSqliteStore](../../src/AL.Workspaces/ResumeSqliteStore.cs) implementuje `IResumeAttemptStore` i zawiera też inicjalizację wspólnego dostawcy SQLite. Osobno wydzielić inicjalizację, potem ocenić zależność od Discovery. Testować plan na danych w pamięci, migrację i blokady na prawdziwym pliku. W Microsoft.Data.Sqlite metody asynchroniczne wykonują pracę synchronicznie, więc sam przyrostek Async nie odciąży UI. [Dokumentacja dostawcy](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)
- **SessionHost i rozszerzenia.** Zachować granicę procesu i bieżące kontrole dostępu, odseparować API Windows za istniejącym kontraktem terminala. Dostawca POSIX wymaga własnych testów PTY, rozmiaru, końca procesu i ponownego podłączenia. Wspólny model widoku nie potwierdza przenośności hosta.
- **Runtime.** Przenieść do Core wyłącznie kontrakty cyklu życia, walidację grafu i uruchamianie z wycofaniem. Pozostawić dispatch, broker, klientów, implementacje Grid i Display oraz rejestrację w Runtime. Zachować oddzielne kontrakty brokera i terminala. Kroki i wynik próby są w [raporcie technicznym](../evidence/REPO-ARCHITECTURE/results.md).

## 4. Kolejność wdrożenia i punkty zatrzymania

```mermaid
flowchart TD
    A["Baza i testy zachowania"] --> B["S1 ochrona dokumentu"]
    B --> C["S2 i S3 zmiana jednego pola i propagacja"]
    C --> D["Profile i skróty"]
    C --> E["Session Manager i decyzja o MVVM"]
    D --> F["Grupy poleceń i składanie w oknie"]
    E --> F
    A --> G["Testy odtworzenia i awarii ruchu ekranu"]
    G --> H["Rozdzielenie koordynatorów okna i workspace"]
    H --> F
    A --> I["Osobne próby połączeń i limitu brokera"]
    I --> J["Core i pełne R01"]
    A --> K["R02 wejścia publikacji i zgodność hosta"]
    K --> L["Dwuwersyjna próba z żywą powłoką"]
    L --> M["Fizyczne przenosiny grup projektów"]
    J --> M
    F --> M
```

Foldery rozwiązania można wprowadzić niezależnie. Dla przenosin plików wewnątrz projektów UI utrzymać nazwy typów i sprawdzić odwołania w testach. Zmiany backendu grupować tak, aby liczba przejść między instalacjami była kontrolowana. Utrzymać dotychczasowe wejście `tools/r02/hosts.ps1` dla starszych klientów.

| Granica odbioru | Dowód wymagany przed wdrożeniem | Możliwość wycofania |
|---|---|---|
| S1–S3 | Próby z [macierzy](REPO-DESKTOP-STUDY.md) przenieść do testów ze sprawdzeniami kończącymi proces błędem. Dodać ponowne otwarcie i starszą v1. | Oddzielne zmiany magazynu i widoku. Zachować ochronę dokumentu także po cofnięciu UI. |
| Model widoku | Uzupełnić próbę Managera o zmianę hosta, zamknięcie w trakcie połączenia i testy bez okien. Wymagać jednego źródła stanu i działającego AOT. | Wycofać adapter i zależność bez migracji preferencji. |
| Workspace | Testy kolejki, kontrolowane awarie w tabeli, scenariusz P3, powrót po ponownym uruchomieniu. | Wymienić jeden adapter operacji. Bez jednoczesnej zmiany schematu SQLite. |
| Runtime | Rozdzielić test dostępności transportu od nasycenia przy zachowaniu obu wymagań. Przejść R01 z przypiętym ModuleApps, managed i Native AOT. | Cofnąć zmianę referencji i sposobu budowy testów razem. |
| Publikacja | Zmierzyć zgodność wejść po izolacji, PID i czas uruchomienia procesów, uprawnienie do zapisu i katalog po przejściu między wydaniami. | Zachować poprzednią zweryfikowaną instalację i jej katalog. Bez kasowania sesji jako sposobu migracji. |

## 5. Kiedy zmienić decyzję o wzorcu

| Rozwiązanie | Gdzie ma przewagę w AL | Sygnał do zastosowania lub rezygnacji |
|---|---|---|
| Obsługa zdarzenia w kontrolce | Fokus, mysz, Esc, krótka walidacja życia dialogu | Zostawić lokalnie, jeśli zmiana dotyczy tylko kontrolek i nie wymaga odczytu danych. |
| Prezenter z jednym rekordem | Stan Busy / dane / błąd ładowania listy hostów | Jedna funkcja Render i prosty test przejść. Rozważyć MVVM, kiedy niezależnie zmieniane pola powodują powtarzanie synchronizacji. |
| MVVM z generowanymi właściwościami | Edycja profilu, wyszukiwanie i filtrowanie, kilka akcji zależnych od zaznaczenia | Adoptować po usunięciu ręcznych kopii stanu i weryfikacji powiadomień, anulowania, rozmiaru oraz działania natywnej paczki. |
| Lokalny model–widok–aktualizacja (MVU) | Reguła wyboru workspace lub przejścia odtwarzania | Wystarczą typowane zdarzenia i funkcja zwracająca kolejny stan oraz opis operacji. Połączenia, okna i SQLite wykonują operacje na zewnątrz. [Model Elmish](https://elmish.github.io/elmish/) |
| ReactiveUI | Widok zależny jednocześnie od filtrów, próbek zasobów i aktywnego połączenia | Zbadać, gdy ręczne łączenie wielu strumieni rodzi wyścigi. Sprawdzić zamknięcie, ponowną aktywację i odpinanie subskrypcji przez [WhenActivated](https://www.reactiveui.net/docs/handbook/when-activated). |
| Jawne składanie zależności w C# | Punkt tworzenia okna, dostawców poleceń, koordynatorów | Wstrzyknąć wyłącznie wymagane operacje. Przy współdzielonym zasobie wskazać właściciela Dispose. Nie mnożyć interfejsów dla klas bez granicy zewnętrznej lub podmiany testowej. |

W tej próbie mierzyliśmy zachowanie dwóch wariantów prezentacji, a także kodu istniejącego i lokalnej poprawki. MVU i ReactiveUI oceniono na podstawie ich mechanizmów. Nie mierzono wydajności tych bibliotek. Na tym etapie rezygnujemy z globalnej magistrali komunikatów, wspólnego magazynu dla wszystkich okien i osobnych projektów dla każdego folderu.

**Najbliższy mały PR.** Dodać do `DesktopPreferencesChecks.cs` zapis po uszkodzonym i nieobsługiwanym odczycie, następnie zmienić `DesktopPreferencesStore.Update`. Potwierdzić zachowanie całego pliku i możliwość pierwszego zapisu. W drugim PR podłączyć zdarzenie jednego pola i sprawdzić 128 kombinacji oraz okno ukryte. Zmiana drzewa, pakiet MVVM i przebudowa hosta mogą pozostać niezależne od tej naprawy.
