# Przegląd układu i wyrównania interfejsu · 20.12.2026

Uzupełnienie [przeglądu projektu](PROJECT-REVIEW.md) (§6 UX/UI). Dotyczy wyłącznie układu: wyrównania, odstępów, rytmu, hierarchii typograficznej i zachowania kontrolek przy zmianie rozmiaru. Cel użytkownika: interfejs jak najprzyjemniejszy dla oka. Ograniczenia z [zasad makiety](../mockups/README.md#visual-rules) obowiązują dalej: gęsty układ, kwadratowe narożniki, brak kart.

## 0. Zakres i źródła

- Kod: HEAD `6958861` (po REVIEW-FIX-01), drzewo czyste poza nieśledzonym `AL/`. Nie zmieniałem żadnego pliku produktu.
- Zrzuty z tego samego HEAD, skopiowane do [evidence/UI-LAYOUT-REVIEW](../evidence/UI-LAYOUT-REVIEW/): próby DesktopDpi 900×580 przy 100% i 200% (Carbon, Paper) oraz regresja Native AOT 1920×1050 (`preview`, `snapshot-probe`). Źródła: `F:\Build\AL\fix01-c\evidence\visual-consistency` i `F:\Build\AL\fix01-lead\regression-verified`.
- Metryki z kodu: liczenie literałów w `src/Apps/AL.Desktop` bez `Diagnostics/` (wzorce `new Thickness(`, `Spacing =`, `FontSize =`, `Height =`).
- Przegląd wykonał prowadzący sam. Niezależnej kontroli nie było.

## 1. Najważniejsze wnioski

1. **Brakuje skali.** W kodzie jest 95 różnych wartości `Thickness`, odstępy 1, 2, 3, 5, 6, 7, 8, 9, 10, 12, 14, 16 i wysokości kontrolek 20, 22, 23, 24, 26, 28, 33. Oko widzi to jako „prawie równo”: kolumny i wiersze różnią się o 1–9 dip.
2. **Każda strona ma własną ramę.** Home, Resources, Settings, Sessions i Layouts różnią się lewym marginesem (8/12/16/18/24), maksymalną szerokością (860/960/1000/640/brak), wyrównaniem (środek lub lewo) i kolorem tła. Przejście między zakładkami przesuwa treść o setki pikseli (LY-03, LY-09, LY-10).
3. **Trzy konkretne błędy układu** widać od razu: lista w Layouts wisi na środku kolumny (LY-01), dialog prześwituje przez 15% przyciemnienia (LY-02), a tytuł panelu jest wcięty o 8 dip dalej niż tekst terminala (LY-05).
4. **Kontrolki nie trzymają motywu.** Checkboxy są niebieskie jak w Windows, a wyłączone przyciski tracą ramkę i wyglądają jak tekst przesunięty względem etykiety (LY-06, LY-07).
5. **Typografia nie ma ról.** Rozmiary 11, 12, 13, 14, 16, 19 i 24 występują obok siebie. Treść dialogu (13) jest większa niż przyciski pod nią (12) (LY-13).
6. **Mocne strony do zachowania:** panel AL Commands ma równe marginesy 8, Resource manager wyrównuje liczby do prawej, fokus panelu ma wspólny obrys, motywy są spójne kolorystycznie, narożniki są kwadratowe.

## 2. „Flex” w Avalonia

Avalonia nie ma flexboxa. Odpowiedniki i pułapki, które powodują opisane niżej usterki:

| CSS | Avalonia | Uwaga w tym kodzie |
|---|---|---|
| `display:flex; justify-content:space-between` | `DockPanel` z `Dock.Right` albo `Grid` z kolumnami `Auto,*,Auto` | Użyte poprawnie w nagłówkach paneli. W Sessions akcja trafia na skraj całej strony (LY-16). |
| `flex:1` | kolumna `*` lub ostatnie dziecko `DockPanel` | OK |
| `gap` | `StackPanel.Spacing`, `WrapPanel.ItemSpacing/LineSpacing` | Obok `Spacing` jest 189 ręcznych marginesów dzieci. |
| `flex-wrap` | `WrapPanel` | Użyty też dla nawigacji i akcji głównych (LY-14, LY-18). Zostaw tylko dla chipów. |
| `align-items:center` | `VerticalAlignment=Center` na każdym dziecku | Brakuje przy „Back to terminal” (LY-04). |
| `margin:0 auto; max-width` | `MaxWidth` z `Stretch` **centruje**, z `Left` przykleja do lewej | Home, Resources i Settings centrują się niejawnie, Sessions i Layouts są przyklejone do lewej (LY-10, LY-23). |
| element z `max-height` w kolumnie | `MaxHeight` z `Stretch` **centruje w pionie** | Przyczyna LY-01. |
| wspólna kolumna w wielu wierszach | `Grid.IsSharedSizeScope` + `SharedSizeGroup` | 0 użyć w całym Desktop. |
| `text-align:right` | `TextAlignment.Right` | 1 użycie w całym UI (`CommandPalette.cs:123`). |

Wyjustowanie tekstu (`Justify`) nie występuje i nie powinno się pojawić. Dla etykiet i komunikatów w wąskich kolumnach właściwe jest wyrównanie do lewej. Liczby w kolumnach do prawej.

## 3. Znaleziska

Ważność: **W** = widoczny błąd, **Ś** = niespójność zauważalna przy pracy, **N** = szlif. Ścieżki względem `src/Apps/AL.Desktop/`. Zrzuty z folderu `docs/evidence/UI-LAYOUT-REVIEW/`.

### A. Błędy układu

| ID | Waga | Opis i dowód | Naprawa i test |
|---|---|---|---|
| LY-01 | W | **Layouts: lista zapisanych układów wisi na środku kolumny.** `Workspaces/Screens/LayoutsView.cs:100` ustawia `saved.MaxHeight = 290`, a lista jest ostatnim dzieckiem `DockPanel` (`:133`) ze `Stretch`. Avalonia centruje taki element w pionie. Na `layouts-1920.png` jedyny wiersz leży na y≈433 z 1050 zamiast pod nagłówkiem (y≈110). | `VerticalAlignment=Top` albo usunięcie `MaxHeight` (przewija sam `ListBox`). Test: górna krawędź listy równa dolnej krawędzi nagłówka (±1 dip). |
| LY-02 | W | **Za słaba separacja dialogu od tła.** `Shell/Dialogs/AlDialogHost.cs:16` używa scrimu o alfa 38 z 255 (15%). Na `dialog-end-terminal-carbon-100.png` i `dialog-rename-carbon-100.png` tekst strony „AL’s Terminal” i skróty wystają wokół okna, a `dialog-recovery.png` pokazuje fragmenty paneli („mpt”) przy krawędziach. | Sprawdź obrys i krycie powierzchni dialogu oraz 15% przyciemnienia obszaru pozostałego wokół niego. Zastosuj decyzję z §7 także w Paper i Arctic. |
| LY-03 | W | **Tło stron skacze.** `Resources/Monitoring/ResourcesView.cs:34` maluje stronę kolorem Surface, a Settings (`Settings/SettingsView.cs:90`), Layouts (`LayoutsView.cs:63`) i Sessions kolorem Background. Na `resources-1920.png` pas nawigacji jest ciemny, a strona jaśniejsza. Na `sessions-1920.png` i `layouts-1920.png` obie części mają ten sam kolor. | Jedno tło stron (Background). Surface tylko dla paneli bocznych i dialogów. Test: kolor tła pięciu stron jest równy. |
| LY-04 | W | **Pasek nawigacji stron.** Przycisk „Back to terminal” (`Shell/WorkspaceToolHost.cs:34-40`, wysokość 22, margines dolny 4, brak `VerticalAlignment`) jest przyklejony do góry, a zakładki mają 28 + 2 dip. Środki różnią się o ok. 2 dip (`settings-carbon-100.png`). Ramka w kolorze Muted jest najjaśniejszą ramką na stronie, jaśniejszą niż ramki przycisków strony. | `VerticalAlignment=Center`, wysokość 28, wariant Ghost ze strzałką i ramką z roli Border. Test: środki pionowe przycisku i zakładek równe (±0,5). |
| LY-05 | W | **Tytuł panelu jest wcięty za daleko.** `Workspaces/Panes/PaneHeader.cs:16` ma stały `Margin(8,0)`, więc przy ukrytej roli (piszący) tytuł zaczyna się na x≈17, a tekst terminala i stopka na x≈9 (`pane-1920.png`). Przy widocznej roli („Synchronizing…”) odstęp jest poprawny (`split-carbon-100.png`). | Lewy margines tytułu równy 0, gdy rola niewidoczna, albo odstęp przez `Spacing`. Test: lewa krawędź tytułu = lewa krawędź treści terminala = lewa krawędź stopki (±0,5) przy 100–200%. |
| LY-06 | Ś | **Wyłączone przyciski tracą ramkę i „skaczą”.** `Workspaces/WorkspaceButtonStyle.cs:44` ustawia tylko `ButtonBackgroundDisabled`. Na `sessions-disabled-carbon-100.png` „Rename”, „Resume session”, „Saved layouts” i „Delete saved session…” wyglądają jak zwykły tekst, wcięty o ok. 9 dip względem etykiety „Session name”. Po włączeniu (`sessions-1920.png`) te same elementy mają ramki. Przyczyna ramki: prawdopodobnie zasób Fluent `ButtonBorderBrushDisabled` (nie sprawdzałem w pakiecie). | Disabled zachowuje ramkę z krycia 40% i tekst z krycia 50%. Pozycja tekstu nie zmienia się między stanami. Test: `Bounds` tekstu przycisku identyczne przed i po `IsEnabled=false`. |
| LY-07 | Ś | **Checkboxy w Settings mają kolor systemowy.** `Settings/SettingsView.cs:56` tworzy `CheckBox` bez zasobów motywu, a w całym kodzie nie ma zasobów `CheckBox*`. Na `settings-carbon-100.png` i `settings-paper-100.png` są niebieskie w obu motywach, choć akcent to zielony (Carbon) i brąz (Paper). Raport REVIEW-FIX-01 zapisuje własne szablony pól wyboru, ale zrzuty ich nie potwierdzają. | Zasoby `CheckBoxCheckBackgroundFillChecked*`, `CheckBoxCheckBackgroundStroke*`, `CheckBoxCheckGlyphForeground*` i `CheckBoxCornerRadius=0` z `ThemeColors` (Accent i tekst na akcencie). Test: kolor zaznaczonego pola równy akcentowi w ośmiu motywach. |
| LY-08 | N | **Paleta zachodzi na pasek okna.** `Commands/CommandPalette.cs:30` ma górny margines 28, a pasek okna 34 dip. Górna krawędź palety (y=28) wchodzi na 6 dip w pasek (`palette-1920.png`). | Margines górny = wysokość paska + 4. |

### B. Rytm, siatka i ramy stron

| ID | Waga | Opis i dowód | Naprawa |
|---|---|---|---|
| LY-09 | W | **Lewa krawędź treści zależy od strony.** Home `(24,10,24,24)` (`Shell/TerminalWindow.AlHome.cs:35-36`), Resources `(8,4,8,12)` (`ResourcesView.cs:45`), nawigacja Settings `(18,14)` (`SettingsView.cs:137,154`), Sessions `(12)` z treścią `(16,8)` (`Workspaces/Catalog/WorkspaceCatalogView.cs:107,128`), Layouts `(12)` i `(12,8)` (`LayoutsView.cs:149,151`). Pasek nawigacji stron ma margines 12. | `PageFrame` z jednym marginesem 16 i wspólną linią tytułu (§4). |
| LY-10 | W | **Szerokość i wyrównanie treści.** Home 960, Resources 860 i Settings 1000 (`SettingsView.cs:19`) są centrowane niejawnie (`Stretch` + `MaxWidth`). Sessions (szczegóły 640 z `Left`, `WorkspaceCatalogView.cs:107`) i Layouts (bez limitu) są przyklejone do lewej. Przy 1920 px lewa krawędź treści Resources (x=538) i Sessions (x=12 i 298) różni się o 250–500 px (`resources-1920.png`, `sessions-1920.png`). | Jedna reguła: strony tekstowe z `MaxWidth` 960 przyklejone do lewej, jak pasek nawigacji. Strony lista–szczegół (Sessions, Layouts) na pełną szerokość ze stałą kolumną listy 240. Decyzja Q-L2. |
| LY-11 | Ś | **Skala odstępów.** 95 różnych `Thickness`. `Spacing`: 8 (20×), 6 (14×), 10 (9×), 12 (7×), 3, 2, 5, 14, 9, 7, 16, 1, 0. `ItemSpacing`: 4, 6, 8, 18. Wartości 3, 5, 7, 9, 14, 18 nie leżą na siatce. | Skala 4/8/12/16/24 plus 2 dla obramowań. Ratchet w narzędziach (§5): liczba literałów spoza skali nie rośnie. |
| LY-12 | Ś | **Wysokości kontrolek.** 20 (3×), 22 (`RowHeight`), 23 (2×), 24 (`BarHeight`), 26 (7×), 28 (`TitleHeight`, 2×), pasek okna 33. Wiersze list: 22 (Layouts), 26 (drzewo Overview), 38 (Sessions, ze zrzutu), 44 (Overview). Wartości 22, 23, 26 i 33 dają połówki pikseli przy 125% i 150% (22×1,25 = 27,5). To wniosek z arytmetyki. Przy 125% nie mam zrzutu, który by go potwierdzał. | Nazwane wysokości 20/24/28/32 i wiersz dwuliniowy 44. Decyzja Q-L1 co do wiersza 22 i 24. |
| LY-13 | Ś | **Typografia bez ról.** Literały 11, 12 (`WorkspaceStyle.FontSize`), 13, 14, 16, 19 i 24, plus domyślne 14 tam, gdzie brak `FontSize`. Dialog: tytuł 16 (`AlDialogHost.cs:87`), treść 13 (`Shell/Dialogs/ConfirmationDialog.cs:34`), przyciski 12. Recovery: nagłówek 19 (`Sessions/Recovery/TerminalWindow.RecoveryHub.cs:38`). Home: tytuł 24. Resource manager: tytuł ~20, pola 15, wiersze 12 (`resource-manager.png`). | Cztery role: Caption 11, Body 12, Subtitle 14 (semibold), Title 18. 24 tylko dla ekranu powitalnego. |

### C. Kontrolki, nawigacja i akcje

| ID | Waga | Opis i dowód | Naprawa |
|---|---|---|---|
| LY-14 | Ś | **Kategorie Settings w `WrapPanel`** (`SettingsView.cs:118-132`). Układają się w dwie nierówne kolumny z osieroconym „Keyboard”, a tekst chipów jest wcięty o 8 dip względem nagłówka „Settings” i pola szukania (x=52 wobec 36 przy 200%, `settings-carbon-200.png`). | Pionowa lista wierszy 24 dip z paskiem akcentu przy aktywnym, tekst na wspólnej lewej krawędzi. |
| LY-15 | N | **Siatka motywów w Settings** zaczyna się 2 dip za lewą krawędzią tekstu i przycisków (x=420 wobec 416 przy 200%). | Margines 0 dla siatki i obrysu zaznaczenia wewnątrz kafla. |
| LY-16 | Ś | **„+ New session” jest 1500 px od listy, której dotyczy.** `WorkspaceCatalogView.cs:75-83` dokuje przycisk po prawej stronie nagłówka całej strony (`sessions-1920.png`, x=1813). | Przycisk w nagłówku kolumny listy, z prawej strony kolumny 240. |
| LY-17 | N | **Szczegóły sesji zajmują 640 z 1600 px** i są przyklejone do lewej (`WorkspaceCatalogView.cs:107`). Reszta strony pusta. Podgląd ekranu ma stałą szerokość. | Podgląd skaluje się do dostępnej szerokości do limitu 960 (LY-10). |
| LY-18 | Ś | **Layouts: akcje daleko od przedmiotu.** „Restore layout” i „Delete saved layout…” są w stopce strony (`LayoutsView.cs:141-146`, y≈1006), ok. 600 px pod podglądem. Wyłączone „Save current layout” wygląda jak tekst obok pola nazwy (zob. LY-06). | Akcje bezpośrednio pod podglądem. Pole nazwy i „Save” w jednym wierszu o tej samej wysokości (24). |
| LY-19 | Ś | **Pasek stanu powtarza informację.** Na `split-carbon-100.png` słowo „Synchronizing” jest trzy razy w jednym pasku: w segmencie celu (`Commands/TerminalWindow.InputBar.cs:72-79`, gałąź `_ => mode`), w komunikacie „Connecting to session host…” i w roli po prawej. Separator 1 px stoi tylko po „Terminal” i „Commands”. | Lewa strona: tryb, cel, komunikat. Prawa: rola. Jedno źródło dla stanu połączenia. |
| LY-20 | N | **Pasek okna.** Stałe `add.Width = 134/26`, `screenOptions.Width = 22` i próg 940 (`Shell/TerminalWindow.Chrome.cs:42,105-106`), wysokość 33 (`:113`). Dwa rytmy przycisków: narzędzia co ≈26 dip, przyciski okna co ≈34. „Connect” przy 900 px nie ma obrysu i wygląda jak etykieta. | Szerokości z tokenów (`ChromeButton` 28, przyciski okna 34 ma zostać). „Connect” z ramką Ghost. |
| LY-21 | N | **Tabele liczbowe.** W Resources i Inspector liczby są wyrównane do lewej (`resources-1920.png`), a `TextAlignment.Right` ma jedno użycie w całym UI. Resource manager wyrównuje liczby do prawej i to jest wzorzec (`resource-manager.png`). | `NumericCell` (prawa krawędź, nagłówek też do prawej) dla Requested/Applied i Reserved/Slot limit. Pola w Resource manager mają 32 dip i czcionkę 15: do 24 i 12. |
| LY-22 | N | **Przyciski w dialogach.** W `dialog-recovery.png` „Close” jest wypełnionym szarym polem, a pozostałe są konturami. W `dialog-rename-carbon-100.png` Cancel ma ok. 60 px, a Rename 65. Między polem a przyciskami jest ok. 40 px pustki. | Minimalna szerokość 72, wypełniony tylko wariant Primary, stały odstęp 16 nad rzędem przycisków. |
| LY-23 | Ś | **Wiersze ustawień są centrowane względem nagłówków sekcji.** `SettingRow` (`Settings/SettingsView.cs:244-248`) ma `Stretch` i `MaxWidth = 640` w pionowym `StackPanel` o szerokości do 964. Wiersze („Default shell”, „Admission domain”, „Edit shortcuts”) zaczynają się więc o połowę różnicy szerokości dalej niż nagłówki sekcji, które są przy lewej krawędzi. Wniosek z kodu, brak zrzutu sekcji „New sessions” do potwierdzenia. | `HorizontalAlignment=Left` dla wierszy, a przy wspólnej ramie `PageFrame` (LY-09) usunięcie lokalnego `MaxWidth`. |

## 4. Proponowany system układu

Wartości w dip. Zachowują gęstość z makiety i zasadę „bez kart”. Zmienia się rytm i hierarchia, a nie ilość miejsca.

| Grupa | Tokeny |
|---|---|
| Odstępy | `Space.Xs=4`, `S=8`, `M=12`, `L=16`, `Xl=24`. Wyjątek `Hairline=2` tylko dla podkreśleń i obrysów. |
| Wysokości | `Caption=20` (stopka panelu), `Row=24` (po decyzji Q-L1, dziś 22), `Bar=24`, `Tab=28`, `Input=28`, `Chrome=32` (+1 obramowania), wiersz dwuliniowy `Row2=44`. |
| Typografia | `Caption=11`, `Body=12`, `Subtitle=14 semibold`, `Title=18`, ekran powitalny 24. Dialogi używają Body i Subtitle. |
| Marginesy stron | Lewy i prawy `L=16`, górny `M=12`, tło stron Background. |
| Narożniki, ramki | 0 dip, ramka 1 px z roli Border. Fokus: obrys z roli Focus (bez zmian). |

**`PageFrame`** (nowy kontrolka w `Shell/Layout/`): `Grid` z rzędami `Auto,*`. Rząd nagłówka (wysokość `Tab`): tytuł Subtitle po lewej, miejsce na akcje po prawej, linia dolna. Rząd treści: `ScrollViewer` z marginesem `L`, `MaxWidth` 960 i `HorizontalAlignment=Left`. Wariant lista–szczegół: kolumny `240, 1, *`, nagłówek listy z tytułem i główną akcją po prawej, wiersze `Row` lub `Row2`. Strony Home, Sessions, Resources, Layouts i Settings składają się na `PageFrame`. Dziś każda z nich buduje własny kontener.

Reguły dla kodu:

1. Tylko stałe z `Metrics` w `Thickness`, `Spacing`, `Height` i `FontSize`. Przy dodawaniu nowej wartości dopisz token.
2. `MaxWidth` i `MaxHeight` zawsze z jawnym `HorizontalAlignment` lub `VerticalAlignment` (LY-01, LY-10).
3. `WrapPanel` tylko dla chipów. Nawigacja i akcje główne w `DockPanel` lub `Grid`.
4. Liczby porównywane w kolumnach do prawej. Etykiety do lewej, bez justowania.
5. Wspólna lewa krawędź: kolumna `Grid` albo `SharedSizeGroup` zamiast powielania stałych `Width`. Tekst przycisku Ghost w kolumnie z etykietami wyrównaj ramką (LY-06), nie ujemnym marginesem.

## 5. Testy i bramki

| Próba | Dowodzi |
|---|---|
| `PageLayoutChecks` (DesktopDpi, 100/125/150/200%) | Lewa krawędź tytułu równa na 5 stronach (LY-09). Wspólny kolor tła (LY-03). Górna krawędź listy w Layouts (LY-01). Środki przycisku i zakładek (LY-04). |
| `ShellLayoutChecks` | Lewa krawędź tytułu panelu, tekstu terminala i stopki (LY-05). Pozycja palety poniżej paska okna (LY-08). Brak powtórzenia „Synchronizing” w pasku stanu (LY-19). |
| `DialogLayoutChecks` | Krycie powierzchni dialogu, obrys i alfa scrimu w ośmiu motywach (LY-02). Rozmiary czcionki dialogu z roli (LY-13). Motyw zaznaczonego checkboxa (LY-07). Pozycja tekstu przycisku przed i po `IsEnabled=false` (LY-06). |
| Ratchet `tools/r02/test_layout_tokens.py` | Liczba literałów `Thickness`, `Spacing`, `Height` i `FontSize` spoza skali nie rośnie względem pliku bazowego. Docelowo 0. |
| Test pikseli | Przy 125% i 150% wymiary pasków, wierszy i przycisków dają pełne piksele urządzenia (±0,01). |

Odbiór wizualny obejmuje zrzuty Home, Sessions, Resources, Layouts, Settings, dialogów, splitu i paska stanu w ośmiu motywach przy 100% i 200% oraz Settings i Layouts przy 125% i 150%. Do porównań użyj istniejących zrzutów z `docs/evidence/UI-LAYOUT-REVIEW/`. Brakujące zrzuty wejściowe przy skalowaniu ułamkowym wykonaj z bazowego buildu przed migracją.

## 6. Plan prac dla kolejnego agenta

Zadanie `UI-LAYOUT-01`, trzy wątki po fazie 0. Zasady wspólne i procedura buildu na `F:\Build` jak w [REVIEW-FIX-01 §3](REVIEW-FIX-01.md).

**Faza 0 (prowadzący)** obejmuje `Shell/Layout/Metrics.cs` z tokenami z §4, API `Shell/Layout/PageFrame.cs` i bazę dla `tools/r02/test_layout_tokens.py`. Jeżeli istniejąca stała różni się od docelowego tokenu, przełącza ją właściciel widoku w fazie A, B lub C. Faza 0 przechodzi 14/14 przed migracją wyglądu. Prowadzący uzgadnia z A i C progi zachowania przy małej szerokości oraz zachowanie przewijania.

| Wątek | Zakres | Pliki | Ustalenia |
|---|---|---|---|
| A · strony | Home, Sessions, Resources, Layouts, Settings, pasek nawigacji stron | `Shell/TerminalWindow.AlHome.cs`, `Shell/WorkspaceToolHost.cs`, `Workspaces/Catalog/WorkspaceCatalogView.cs`, `Workspaces/Screens/LayoutsView.cs`, `Resources/Monitoring/ResourcesView.cs`, `ResourceDisplay.cs`, `ResourceInspector.cs`, `Settings/SettingsView.cs`, test `PageLayoutChecks.cs` | LY-01, 03, 04, 09, 10, 14–18, 21, 23 |
| B · dialogi i kontrolki | Scrim, typografia dialogów, przyciski, checkboxy, wyłączone przyciski, paleta | `Shell/Dialogs/**`, `Sessions/Recovery/TerminalWindow.RecoveryHub.cs`, `Workspaces/WorkspaceButtonStyle.cs`, `Terminal/ThemeColors.cs`, `Terminal/TerminalWindow.Theme.cs`, `Commands/CommandPalette.cs`, test `DialogLayoutChecks.cs` | LY-02, 06, 07, 08, 13 (dialogi), 22 |
| C · powłoka i panele | Nagłówek i stopka panelu, pasek stanu, pasek okna, zakładki, wysokości | `Workspaces/Panes/PaneHeader.cs`, `PaneFooter.cs`, `WorkspacePaneView.cs`, `Commands/TerminalWindow.InputBar.cs`, `Shell/TerminalWindow.Chrome.cs`, `Sessions/TerminalWindow.SessionTabs.cs`, `Sessions/Overview/*View.cs`, `Resources/Budgets/BudgetWindow.cs`, test `ShellLayoutChecks.cs` | LY-05, 11, 12, 13 (reszta), 19, 20 |

Odbiór obejmuje 14/14 Debug i Release, `tools/r02`, makietę 6/6, Native AOT 8/8 i nowe próby z §5. Każda poprawka zachowania ma dowód FAIL sprzed zmiany oraz PASS po niej. Prowadzący rejestruje nowe próby we wspólnym `DesktopDpi/Program.cs` i aktualizuje gęstość makiety. Wątki edytują swoje osobne pliki testów. Współdzielone pliki i zasoby tematyczne integruje prowadzący.

## 7. Decyzje na iterację

| ID | Decyzja | Konsekwencja |
|---|---|---|
| Q-L1 | 24 DIP dla pojedynczego wiersza | Przy 125% i 150% wysokość wynosi odpowiednio 30 i 36 px. Wiersze wieloliniowe mają własny token, a pola i akcje korzystają z roli odpowiedniej dla danej powierzchni. Rozmiar tekstu terminala pozostaje ustawieniem terminala. |
| Q-L2 | Wyrównanie do lewej i wspólna oś z nawigacją | Limit 960 DIP dla bloku tekstowego na Home, Resources i Settings. Sessions i Layouts wykorzystują szerokość dostępną dla układu lista–szczegół. Podgląd w szczegółach ma limit 960 DIP. |
| Q-L3 | Comfortable jako późniejsza iteracja | W tej iteracji jedna skala. Tokeny mają umożliwić osobną ocenę czcionki 13 DIP i wiersza 28 DIP po odbiorze wariantu podstawowego. |

Wątki stosują decyzje z tej sekcji w razie rozbieżności z propozycjami w §3–§5.

- **Dialogi.** Zachowaj wcześniej uzgodnione przyciemnienie tła o 15%. `AlDialogHost.ApplyTheme` już nadaje dialogowi powierzchnię `Surface`. W LY-02 sprawdź osobno krycie tej powierzchni, czytelność obrysu i wygląd przyciemnionego obszaru wokół dialogu. Weryfikuj piksel wewnątrz formularza i piksel poza nim. Zachowaj Esc oraz oddanie fokusu po zamknięciu.
- **PageFrame.** Rama współdzieli tło, nagłówek i marginesy. Każda strona zachowuje własność przewijania swojej zawartości. Lista Layouts i Sessions mają własny przewijany obszar. Wąskie okno musi zachować dostęp do listy, szczegółów i głównych akcji bez przewijania całej powłoki w poziomie.
- **DPI i metryki.** Sprawdź renderowanie przy 100%, 125%, 150% i 200%. Pełne piksele dotyczą tokenów wysokości i geometrii po zaokrągleniu układu. Nominalna ramka 1 DIP, glify, 33 DIP całego paska z ramką i szerokości wyliczane z treści nie podlegają temu samemu testowi arytmetycznemu. Porównania wykonywane są w tej samej przestrzeni współrzędnych.
- **Kontrolki.** Przycisk pozostaje w tym samym miejscu podczas wyłączenia. Warianty z ramką zachowują czytelną ramkę z motywu. Ghost zachowuje swoją geometrię. Pole wyboru korzysta z motywu także podczas fokusu, najechania i wyłączenia. Ustal faktycznie używane zasoby przypiętego Fluent przed ich zmianą.
- **Spójność a migracja.** Kontrola metryk blokuje przyrost wyjątków w migrowanych powierzchniach i dokumentuje uzasadnione wyjątki. Aktualizacja makiety dotyczy decyzji o gęstości i wspólnej osi stron. Odbiór scenariuszy LY-01, LY-06 i LY-19 wynika z pomiaru geometrii lub stanu UI.

## 8. Czego nie sprawdzono

- Zrzutów przy 125% i 150% (poza kaflami motywów). LY-12 w części połówek pikseli opiera się na arytmetyce.
- Strony Home na bieżącym HEAD (brak zrzutu) oraz okien Host Manager, Extensions, Find i Recovery hub przy 100%.
- Wąskich okien poniżej 700 dip dla stron innych niż Settings (Settings ma przełączenie na pasek górny przy 680).
- Rzeczywistego DPI ekranu użytkownika i renderowania tekstu.
- Przyczyny zniknięcia ramki wyłączonych przycisków (LY-06) w kodzie pakietu Fluent.

## 9. Polecenie dla prowadzącego

> /goal Wykonaj UI-LAYOUT-01 w `E:\Git\AL` według §3–§7 tego dokumentu. Zacznij od fazy 0 i zabezpieczenia zastanego drzewa roboczego. Następnie przydziel równolegle A (strony), B (dialogi i kontrolki), C (powłoka i panele). Każdy wykonawca otrzymuje własne ID LY, ścieżki, symbole CodeGraph, zasady z §7 oraz kryteria odbioru. Prowadzący jest właścicielem integracji, wspólnej rejestracji prób, makiety i końcowej regresji. Używaj `rtk proxy`, CodeGraph oraz `F:\Build\AL\ui-layout-01-<lead|a|b|c>` dla buildów, stagingu i TEMP/TMP. Zapisz wyniki, zrzuty i dowody wcześniejszych błędów. Commity czekają na osobną zgodę.
