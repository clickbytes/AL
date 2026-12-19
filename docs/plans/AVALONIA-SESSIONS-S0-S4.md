# Pełne sesje S0–S4 · graf wdrożenia w Avalonia

[Model i przykład 1/2/5/4](AVALONIA-SESSIONS.md) · [Punkt odniesienia V7](../evidence/AVALONIA-G2V/V7/results.md) · [Regresja D1–D4 i R](AVALONIA-G2V-V4-V7.md)

**Stan 19.12.2026.** [G1 zaliczone](../evidence/AVALONIA-SESSIONS/S1/results.md) · [S2 i pierwsze S3](../evidence/AVALONIA-SESSIONS/S2/results.md) · [Wznowienie P3 i odzyskiwanie P4](../evidence/AVALONIA-SESSIONS/S3/results.md). Katalog, dwa poziomy podziału, ruch między oknami, zapis ostatniego ekranu i wznowienie obserwatorów działają w Avalonia na Windows. Odbiór G2–G4 jest częściowy. [Pozostałe próby i przydziały per plik](../evidence/AVALONIA-SESSIONS/S3/acceptance.md) obejmują niezależny licznik startów, sidebar, wyścigi i fizyczne DPI.

## Graf i harmonogram

```mermaid
flowchart TD
  V7["V7 · punkt odniesienia Windows"] --> S0["S0.L · kontrakt ID, operacji i przykładów"]
  S0 --> A1["S1.A · drzewo ekranów i walidacja"]
  S0 --> B1["S1.B · katalog i retencja SQLite"]
  S0 --> L1["S1.L · kontekst okna i izolacja zapisu"]
  A1 --> M["S1.M · odczyt v1, zapis v2, AOT"]
  B1 --> M
  M --> G1{"G1 · A i B rozłączne, v1 czytelne?"}
  L1 --> G1
  G1 -->|tak| A2["S2.A · ekrany i dwa poziomy podziału"]
  G1 -->|tak| B3["S3.B · plan wznowienia per terminal"]
  G1 -->|tak| L2["S2.L · katalog, karty i polecenia"]
  A2 --> G2{"G2 · 60/40, fokus i przenoszenie?"}
  L2 --> G2
  G2 -->|tak| L3["S3.L · zapis i wznowienie kilku okien"]
  B3 --> L3
  L3 --> G3{"G3 · 1/2/5/4 po wznowieniu?"}
  G3 -->|tak| A4["S4.A · obraz i interakcja"]
  G3 -->|tak| B4["S4.B · izolacja, utrata hosta, awarie"]
  A4 --> R["S4.L · wspólna paczka i powtórki"]
  B4 --> R
  R --> G4{"G4 · regresja i raport"}
  G1 -->|błąd| S0
  G2 -->|błąd| A2
  G3 -->|błąd| L3
  G4 -->|błąd| F["Wróć do właściciela pierwszej rozbieżności"]
  G4 -->|zaliczone| H["SoftwareGraph CURRENT i lista otwartych prób"]
```

L prowadzi integrację. A to Luna, B to Sol. To proponowane przydziały na następną iterację. Każdy dostaje treść swojego węzła, kontrakt S0, wskazane pliki, przykład i wynik poprzedniej bramki. Bez wspólnej edycji pliku. Zmiany w plikach wspólnych, rejestrację testów w Program.cs oraz uruchomienia na wspólnym pulpicie wykonuje L. Po zmianach A czyta różnice B i odwrotnie. L sprawdza poprawki oraz uruchamia testy z połączonego drzewa. Przy ocenie kodu L recenzentem jest autor sąsiedniej gałęzi.

| Czas od startu pierwszej godziny | L | A | B | Rezultat |
|---|---|---|---|---|
| 00–10 min | S0, identyfikatory i stan wyjściowy | Przykład dwóch drzew | Izolowana baza v1 | Uzgodnione typy i niezmienne dane testowe |
| 10–30 min | S1.L, test dwóch okien A i okna B | S1.A | S1.B | Pierwsze testy na osobnych plikach |
| 30–40 min | S1.M po dostarczeniu kontraktów | Recenzja katalogu | Recenzja walidacji | Test migracji i odmowy błędnego zapisu |
| 40–50 min | Integracja G1 i start regresji | Poprawki modelu | Poprawki magazynu | Próba A/B z zachowaniem historii |
| 50–60 min | Wynik, dowody, punkt wznowienia | Kontrola mapowania ID | Kontrola retencji | G1 lub dokładny pierwszy błąd |

Czasy są budżetem pracy. G1 wymaga wyników testów nawet po upływie godziny. Kolejne bloki prowadzą odpowiednio do G2, G3 i G4. Przy każdym przeglądzie co 10 minut zapisać gotowe węzły, pierwszy blokujący przypadek, właściciela i następny test. Wynik negatywny kierować do autora przyczyny. Strzałki powrotne pokazują punkt ponownej integracji.

## S0.L · ustalenia do prototypu

- Sesja użytkownika ma trwałe WorkspaceId. Nazwa może się zmieniać. SnapshotInfo.Id oznacza pojedynczy zapis. Klucz terminala to WorkspaceSessionLink(OwnerGeneration, SessionId). Nie zmieniać protokołu, nie przekazywać WorkspaceId do operacji hosta. PID jest dowodem pomocniczym.
- Na początek jedno okno należy do jednej pełnej sesji. Jedna sesja może zajmować kilka okien. Na ekranie przechowujemy drzewo paneli i ActivePaneId. W oknie przechowujemy listę ekranów, drzewo widocznych ScreenId i aktywny ekran. Karta wybiera ekran. Ukryty ekran istnieje nadal. Karty narzędzi nie tworzą ekranów.
- **New session** tworzy A z domyślną powłoką. **New screen** dodaje ekran z nowym terminalem. **Split view** wybiera istniejący ekran tej sesji i pokazuje go obok aktywnego. **Split terminal** tworzy powłokę albo widok istniejącego terminala tej sesji. Nowy widok domyślnie obserwuje. Współdzielenie między pełnymi sesjami zostaje poza prototypem.
- **Maximize screen** czasowo pokazuje jeden ekran. Powrót odtwarza proporcje i fokus. F11 nadal dotyczy okna. Przeniesienie ekranu zachowuje ScreenId oraz PaneId. Operacja kończy się dopiero po gotowości celu. Błąd pozostawia źródło bez zmian.
- **Close pane** usuwa widok i zwija pusty podział. Ostatni panel zamyka ekran. Zamknięcie ostatniego ekranu proponuje zapis i odłączenie. Anulowanie lub błąd zapisu zostawia widok. **End terminal** wymaga bieżącego prawa zapisu do określonego terminala. Zbiorcze kończenie procesów poza zakresem.
- Osobne zapisy układu i katalog sesji. Usunięcie wersji nie usuwa sesji. Magazyn ma już WorkspaceSnapshotStore.Delete. Przed podłączeniem do UI sprawdzić zakres ID i uprawnienia. Ta akcja nie blokuje S1.

### Stałe dane odbioru

| Przypadek | Pełne sesje / ekrany / panele / unikatowe żywe terminale | Oczekiwanie |
|---|---|---|
| P1 | 1/1/1/1 | Domyślna powłoka bez dodatkowego selektora |
| P2 | 2/3/3/3 | A w dwóch oknach, B w trzecim. Zapis A pomija B. Lista B nie zawiera zapisów A |
| P3 | 1/2/5/4 | A ma Kod 60% i Testy 40%. Kod ma edytor, build i logi. Testy mają runner i podgląd tych samych logów. Aktywny runner |
| P4 | 1/2/5/0 | Po utracie generacji pozostają pozycje i profile. Brak automatycznej powłoki i odtwarzania poleceń |

Pomiary wykonywać na izolowanym hoście. Liczyć unikatowe pary generacja i ID, osobno rejestrować liczbę wywołań startu profilu. Odczyt stanu końcowego mógłby ukryć proces uruchomiony i szybko zamknięty.

## S1 · trwałość i izolacja

Skróty ścieżek w dalszych tabelach. W = `src/AL.Workspaces/`, D = `src/AL.Desktop/`, TW = `tests/Unit/AL.Workspaces.Tests/`, TD = `tests/Unit/AL.Desktop.Tests/`. Znak + oznacza nowy plik. Numery linii dotyczą punktu wyjścia V7.

| Węzeł | Plik i symbol | Zmiana i warunek lokalny |
|---|---|---|
| S1.A | W/+WorkspaceScreenLayout.cs | Czyste typy liścia ScreenId i rozgałęzienia o osi oraz proporcji. Oddzielić od WorkspaceNodeSnapshot. Operacje pokaż obok, zwijaj, przenieś, wybierz. Odrzucić powtórzony liść i obcą referencję. |
| S1.A | W/WorkspaceSnapshotValidation.cs:8 Validate, :37 ValidateNode | Sprawdzić przynależność do okna i widoczność aktywnego ekranu. Zachować limity 8 okien, 24 kart na okno, 4 paneli na kartę i 256 KiB. Ograniczyć głębokość obu drzew przed rekurencją i sprawdzić zgodność z MaxDepth JSON. |
| S1.A | TW/+ScreenLayoutChecks.cs | P3 ważny, piąty panel jednego ekranu nieważny. Puste ID, powtórzony ekran, brak aktywnego panelu i wadliwa proporcja dają jawny błąd. Wspólne ID terminala przy różnych PaneId jest poprawne. |
| S1.B | W/+WorkspaceCatalogStore.cs | Wspólna baza, osobna odpowiedzialność katalogu. Utwórz, wylistuj, zmień nazwę, znajdź po ID. Oddziel aktywną sesję od ostatniej nazwanej wersji. Nie twórz drugiej bazy. |
| S1.B | W/WorkspaceSnapshotStore.cs:31 SaveCore, :72 List, :92 ReadLatest, :170 Migrate | Wspólna migracja transakcyjna. SQLite user_version wynosi 2, format zapisu wynosi 1. Katalog uzupełnić raz dla historycznych workspace_id. Zachować ID, dane, daty i zapisy nazwane. Zapis i aktualizacja wpisu w jednej transakcji. Retencja wyłącznie per WorkspaceId. |
| S1.B | TW/+WorkspaceCatalogChecks.cs, TW/SqliteFailureChecks.cs | Dwa otwarcia bazy, kolizja ID, cofnięcie przerwanej migracji, baza nowsza od programu, 11 automatycznych A przy limicie 10 oraz zapis B i nazwany A. Sprawdzić ponownym odczytem. |
| S1.L | D/WorkspaceStorage.cs:7, D/+WorkspaceContext.cs, D/TerminalWindow.cs | Stałe ID wyłącznie dla zgodności z historią. Wstrzyknąć kontekst przed powiązaniem okna z hostem. Nowe okno dziedziczy ID tylko przy jawnym otwarciu lub przeniesieniu w obrębie sesji. |
| S1.L | D/TerminalWindow.Snapshots.cs:61 SaveMainSnapshotAsync, :96 CaptureMainWindow, D/PaneWorkspaceWindow.Snapshots.cs:146 CaptureSnapshot | Zastąpić globalny wybór lifetime.Windows filtrem po WorkspaceId w obu ścieżkach. Zebrać spójne dane na wątku UI przed await. Serializować automatyczne zapisy tej samej sesji. Nie nadpisać ostatniego dobrego zapisu pustym układem podczas przenosin. |
| S1.L | D/LayoutsView.cs:185 i :221, D/WorkspaceSnapshotDialog.cs:85, D/PaneWorkspaceWindow.Snapshots.cs:22 | Przekazać wybrane ID do List i sprawdzić je po Load oraz przed zastosowaniem wyniku. Opóźniona odpowiedź A po przełączeniu na B nie zmienia widoku B. |
| S1.M · L | W/WorkspaceSnapshot.cs:12–39, W/+WorkspaceSnapshotCodec.cs, TW/Program.cs | Zachować odczyt oryginalnego formatu v1. Mapować Tab.Id na ScreenId, ActiveTabId na jedyny widoczny liść, pozostałe karty ukryte. Nowy zapis v2. Zarejestrować typy w WorkspaceSnapshotJson dla Native AOT. Uzgodnić wywołania kodeka z B przed zmianą magazynu. |

**G1.** Uruchomić P1 i P2, otworzyć rzeczywisty zapis v1 wygenerowany przed zmianą, zapisać nową wersję i ponownie odczytać obie. Nie przepisywać oryginału podczas odczytu. Nieznana wersja pozostawia bazę bez zmian. Testować również dwa okna tej samej sesji zapisujące w odwrotnej kolejności. Przy błędzie zatrzymać podłączanie UI.

## S2 i S3 · praca równoległa po G1

W G1 okna A/B tworzy próba integracyjna z jawnym kontekstem. W S2 użytkownik wykonuje ten sam scenariusz z poziomu aplikacji. B pracuje nad planowaniem wznowienia bez zależności od kontrolek Avalonia.

| Węzeł | Plik i symbol | Zmiana i warunek lokalny |
|---|---|---|
| S2.A | D/WorkspaceTabs.cs:5 WorkspaceTab, :18 Sync, :25 AddRestoredView | ViewId mapować na trwałe ID ekranu. Nie tworzyć karty dla każdego procesu zwróconego przez host. Wyjście pierwszej powłoki nie usuwa sąsiednich paneli. |
| S2.A | D/+ScreenLayoutView.cs, D/WorkspaceLayoutView.cs, D/WorkspaceLayout.cs | Zewnętrzny kontener rozmieszcza ekrany, wewnętrzny nadal obsługuje podziały terminali. Jedna kontrolka ma jednego rodzica. Separator ma cienką linię i szerszy obszar przeciągania. Zmiana wewnętrznego podziału zachowuje 60/40. |
| S2.A | D/TerminalWindow.Panes.cs:139 DisplayTabLayout, :169 ShowPaneLayout, :274 MovePrimaryPaneAsync | Oddzielić przeniesienie ekranu od przeniesienia panelu. Cofnąć operację po błędzie celu. Powiększenie i powrót nie zmieniają połączeń ani prawa do wejścia. |
| S2.A | TD/WorkspaceLayoutChecks.cs, TD/+ScreenFocusChecks.cs | Zmiana aktywnego panelu, zniknięcie aktywnego ekranu, powrót z narzędzia, ruch między oknami, nieudany ruch oraz brak dodatkowych wywołań startu. |
| S2.L | D/SessionOverviewView.cs, D/TerminalWindow.Layout.cs:121–154, D/TerminalWindow.Tools.cs | Sidebar grupuje sesje → ekrany → terminale. Etykieta pokazuje liczbę ekranów i unikatowych terminali. Usunąć założenie o zawsze obecnym procesie w entries.First. Zachować puste panele i narzędzia. |
| S2.L | D/TerminalWindow.Commands.cs, D/CommandPalette.cs, D/TerminalWindow.InputBar.cs | Jeden zestaw akcji dla menu i palety. Wyświetlać nazwę celu. Sprawdzać bieżące ID, generację i uprawnienia przy wykonaniu. Escape zamyka warstwę i wraca do właściwego panelu. Skróty narzędzi nie trafiają do PTY. |
| S3.B | W/WorkspaceRestorePlanner.cs:14 Plan, :36 PlanPane, W/+WorkspaceAttachPlan.cs | Grupować żywe powiązania po pełnej parze generacja i ID. Zachować wynik per PaneId oraz statusy Unbound, AttachAvailable, Closed, Interrupted, Unknown. Wiele obserwacji jest dozwolone. Brak automatycznego przejęcia. |
| S3.B | TW/+WorkspaceAttachChecks.cs | Ten sam terminal na dwóch ekranach. Ten sam SessionId przy innej generacji. Brak profilu, brak inwentarza, zamknięty proces, spóźniona odpowiedź. Plan nie startuje profilu. |
| S3.L | D/TerminalWindow.Snapshots.cs:142 PlanMainRestore, :152 RestoreMainLayoutAsync, :185 OpenRestoredMainWindowAsync, :201 ShowRestoredMainWindowAsync | Odczytać układ, zweryfikować przynależność i bieżący inwentarz. Najpierw przygotować wszystkie okna, potem przyłączyć obserwatorów, ustawić fokus i odblokować zapis. Odróżnić wznowienie całości od podglądu pojedynczej migawki. |
| S3.L | D/TerminalWindow.Snapshots.cs:276 StartRestoredMainProfileAsync, :361 TryCloseRestoredTabAsync, D/PaneWorkspaceSnapshotMapper.cs | Start tylko na jawne żądanie. Odłączyć stare powiązanie przed podmianą. Po await sprawdzić, czy panel i próba nadal istnieją. Błąd jednego przyłączenia zostawia pusty panel z akcją ponowienia. |
| S3.L | D/+WorkspaceRestoreCoordinator.cs, D/WorkspaceStorage.cs | Jeden koordynator próby na sesję. Powtórne Resume aktywnej sesji ustawia fokus. W razie błędu tworzenia okna zwolnić tylko zasoby tej próby, zachować dotychczasowe okna, procesy i ostatnią migawkę. |

**G2.** Wykonać P3 z menu i przez paletę. Zmienić proporcję w Kod, powiększyć Testy, przywrócić, przenieść Testy do drugiego okna i z powrotem. Wysłać różne znaczniki wejścia do edytora i runnera. Każdy pojawia się tylko w swoim terminalu. Współdzielone logi mają dwie obserwacje tego samego strumienia. Od utworzenia czterech terminali licznik startów pozostaje równy cztery.

**G3.** Zapisać P3, odłączyć całość, wznowić przy działającym hoście. Porównać zestaw kluczy terminali, PID-y, kolejność i proporcje, aktywny ekran i panel. Obserwator nadal wymaga przejęcia. Wykonać P4 po wymianie hosta. Jawny start jednego profilu tworzy dokładnie jeden nowy terminal. Zmiana aktywnej sesji podczas ładowania nie przekierowuje wejścia.

## S4 · odbiór wspólnej paczki

| Próba | Właściciel i punkt zaczepienia | Dowód i kryterium |
|---|---|---|
| S4.A | A · tests/Integration/DesktopDpi/WorkspaceInteractionChecks.cs, D/ToolNavigationProbe.cs:18,42 | P1, P3, sidebar, paleta, powiększenie i powrót. Symulowane 100/150/200%, osiem motywów. Zapisać rozmiar, skalę, fokus i obrazy. Osobno fizyczne F11, mysz oraz monitory o różnej skali. |
| S4.B | B · D/WorkspaceSnapshotProbe.cs:68 CheckLiveOwnerAsync, :142 CheckMainWindowAsync, D/PaneWorkspaceProbe.cs | Zachować dotychczasowy test jednego okna z Windows.Single(). Dodać osobny P2 z trzema oknami i P3 w jednym oraz dwóch oknach. Sprawdzić P4, zmianę właściciela, niedozwolony zapis obserwatora i utratę praw między pokazaniem menu a akcją. |
| S4.B | B · TD/+WorkspaceRestoreFailureChecks.cs | Kontrolowane opóźnienie odpowiedzi, anulowanie, awaria drugiego okna i zamknięcie panelu podczas await. Bez stałego sleep. Porównać liczbę połączeń, procesów i zawartość ostatniego zapisu przed oraz po błędzie. |
| S4.L | L · D/PreviewProbe.cs, TD/Program.cs, TW/Program.cs, tests/Integration/DesktopDpi/Program.cs | Zarejestrować testy i sprawdzić, że faktycznie wykonano nowe ścieżki. Każdy raport zawiera identyfikator paczki i próby. Przechwycić obrazy bez prywatnej zawartości terminala. |

### Procedura wspólna dla G1–G4

1. W katalogu głównym sprawdzić `rtk proxy codegraph status`. Użyć `rtk proxy codegraph callers CaptureMainWindow` oraz `rtk proxy codegraph impact WorkspaceSnapshot` przy zmianach kontraktu. Aktualizować wyłącznie nieaktualny istniejący indeks.
2. Wykonać D1–D4 oraz pełne R według [poleceń V7](AVALONIA-G2V-V4-V7.md). Podstawić S1, S2, S3 lub S4 w nazwach katalogów. Nowy katalog dla każdej próby. Wymagać Windows Native AOT 8/8 i WindowRecovery oraz wyników P właściwych etapowi. Próby na tej samej sesji interaktywnej wykonywać kolejno.
3. Dla G4 powtórzyć pełny przebieg na tej samej paczce z nowymi identyfikatorami. Cztery dodatkowe przebiegi preview i workspace-probe. Przy niestabilności zachować pierwszy błąd, wskazać warunek gotowości i odtworzyć przed poprawką. Zmiana binariów wymaga nowej paczki.
4. W `docs/evidence/AVALONIA-SESSIONS/S<n>/results.md` zapisać komendy, wynik oczekiwany i rzeczywisty, obsłużone przypadki, pierwszą różnicę, recenzenta oraz następny węzeł. Dołączyć raporty, zanonimizowane obrazy i mapę ID z próby na izolowanym hoście. Odróżnić brak sprzętu od niepowodzenia testu.
5. Uzupełnić IT-0011B.scope.json oraz IT-0011B.brief.md. Wykonać lokalne snapshot → preview → publish → handoff według [SoftwareGraph](../SOFTWAREGRAPH.md) i sprawdzić CURRENT. Nie oznaczać niepełnej próby jako zaliczonej.

**Blokery odbioru** obejmują mieszanie A/B, utratę historii, niezamierzony start lub zakończenie procesu, przejęcie bez bieżących uprawnień, wejście do złego panelu oraz niezaliczoną regresję. Brak fizycznej próby DPI pozostawia odbiór sprzętowy częściowy. Ten graf nie obejmuje startu rozmów AI, synchronizacji zdalnej ani publikacji wydania.
