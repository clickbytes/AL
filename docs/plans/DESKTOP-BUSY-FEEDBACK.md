# Informacja o trwających operacjach w AL Desktop

Pierwsze wdrożenie obejmuje Session Manager. Obecnie `HostListPresenter` używa tego samego stanu `Loading` do odczytu listy i otwierania hosta. `TerminalWindow.Manager` blokuje wszystkie wiersze wraz z przyciskiem Refresh, a opis nad listą jest jedynym sygnałem. Odświeżanie usuwa poprzednie wiersze. Użytkownik powinien widzieć przy akcji, co trwa, czego jeszcze może użyć i jaki był wynik.

## Stan i odpowiedzialność

- **Presenter funkcji** jest właścicielem operacji. Zachować istniejące `PresentationPhase` dla danych widoku. Osobno opisać trwającą pracę, zawierającą rodzaj operacji, jej identyfikator, stabilny klucz celu, etykietę i opcjonalnie rzeczywisty postęp. Błąd odświeżania może współistnieć z wyświetlonymi danymi.
- **Wspólne kontrolki** dostają stan do wyświetlenia. Proponowane elementy w `src/Apps/AL.Desktop/Shell/Feedback/` to wskaźnik postępu z tekstem oraz prezenter stanu sekcji. Istniejący `WorkspaceButtonStyle` dostaje kompozycję dla przycisku w trakcie pracy. Sam przycisk pozostaje natywnym Avalonia `Button`. Zachowuje wariant, rozmiar, etykietę dostępną dla czytnika i obsługę klawiatury.
- **Konkretna operacja** decyduje, które następne akcje kolidują. Wskaźnik nie zastępuje walidacji celu, uprawnień, blokady ponownego wykonania ani obsługi błędów. `SessionController.Busy` dalej służy do koordynacji operacji hosta. Prezentacja korzysta z rodzaju i celu operacji, aby wskazać właściwe miejsce w UI.
- **Cykl życia** należy do właściciela powierzchni. Wynik może aktualizować widok tylko przy zgodnym identyfikatorze operacji i otwartym widoku. Starsze odpowiedzi po odświeżeniu, zmianie celu lub zamknięciu są ignorowane. Zakończenie zwalnia stan zajętości również po błędzie. Akcja Cancel jest dostępna, gdy istnieje bezpieczne anulowanie. Close może zamknąć sam widok, a rozpoczęty proces zachowuje własny cykl życia.

## Miejsce i forma sygnału

| Zakres pracy | Zachowanie UI | Przykład |
|---|---|---|
| Przycisk lub wiersz | W tym samym miejscu pojawia się wskaźnik i podpis czynności. Szerokość przycisku i położenie wiersza pozostają stabilne. Powtórzenie tej samej komendy jest zablokowane. | `Open host` → `Opening host…`, `Apply` → `Applying…`. |
| Sekcja bez danych | Widoczny wskaźnik z opisem na miejscu sekcji. Po odpowiedzi osobny widok pustego wyniku lub błąd z Retry. | `Checking available hosts…` podczas pierwszego otwarcia. |
| Odświeżenie sekcji | Poprzednie dane i pozycja przewijania są zachowane. Pasek sekcji pokazuje, że dane są odświeżane. Po błędzie poprzednie wyniki są oznaczone jako nieaktualne. | `Refreshing hosts…`, a po błędzie `Couldn't refresh. Showing last results.` |
| Formularz lub dialog | Wskaźnik przy zatwierdzeniu, pola zmieniane przez operację są czasowo zablokowane, wartości i fokus zachowane. Pełna nakładka tylko gdy cała powierzchnia zależy od wyniku. | Zapis ustawień, odtwarzanie layoutu. |
| Zadanie długie lub w tle | Jeśli użytkownik może przejść do innego widoku, stan jest dostępny w miejscu związanym z operacją i w istniejącym pasku statusu, kiedy wymaga uwagi. | Przywracanie okien. Automatyczny polling i odczyty metryk nie animują stale widoku. |

Wskaźnik nieokreślony jest domyślny. Pasek z wartością lub licznik, np. `Restoring window 2 of 3`, pojawia się wyłącznie wtedy, gdy dane odzwierciedlają wykonane jednostki pracy. Brak czasu pozostałego, gdy operacja go nie zgłasza. O opóźnieniu można poinformować tekstem `Still checking hosts…` nawet bez procentu.

## Motywy i dostępność

- Kolory pochodzą z `TerminalTheme` i `ThemeColors`. Na tle przycisku wskaźnik bierze kontrastowy kolor jego etykiety, poza przyciskiem używa akcentu motywu. Błąd ma opis i kolor ostrzeżenia. Styl bazowy zachowuje kwadratowe rogi, przycisk ma miejsce na glif lub wskaźnik.
- Semantyka, blokada ponowienia oraz tekst stanu są aktualne od początku. Proponowany próg animacji to 150 ms, żeby szybkie operacje nie migały. Jeśli animacja wystartuje, można wygasić ją łagodnie bez opóźniania publikacji wyniku. Po około 3 s pokazać komunikat o dłuższym oczekiwaniu tam, gdzie ma to znaczenie. Progi mają nazwane stałe i są sprawdzane z kontrolowanym zegarem.
- Tekst oraz dostępna nazwa informują o operacji niezależnie od koloru. Czytnik ogłasza rozpoczęcie i wynik co najwyżej raz na operację. Sprawdzić obsługę klawiatury i ustawienia ograniczające ruch. W trybie ograniczonej animacji wystarczy statyczny znak z etykietą. Zmiana motywu w trakcie pracy aktualizuje kolory bez resetowania operacji.

## Kolejność wdrożenia

1. **Stan Session Managera.** W `Sessions/Hosts/HostListPresenter.cs` rozróżnić pierwszy odczyt, odświeżanie i otwieranie konkretnego hosta. Zachować listę po błędzie odświeżania. Zachować sprawdzenie uprawnień do otwarcia oraz zgodności celu przy wykonaniu. Klucz wiersza opierać na PID i czasie startu, jeśli jest dostępny. Gdy identyfikacja jest niepełna, nie przenosić działania na kolejny wynik o tym samym PID.
2. **Widok Session Managera.** W `Sessions/Hosts/TerminalWindow.Manager.cs` obsłużyć stan sekcji hostów i przycisku otwieranego wiersza. Kolejne uruchomienia hosta w tym oknie są zablokowane do zakończenia poprzedniego, ale lista pozostaje czytelna i przewijalna, a Close działa. W pierwszej wersji Refresh czeka na zakończenie otwierania, by nie wymieniać wiersza w trakcie tej operacji. Aktualizacja samego stanu nie odbudowuje listy. Błąd otwarcia trafia przy wierszu, jeśli wiersz jest dostępny, lub do komunikatu sekcji.
3. **Potwierdzenie uruchomienia.** W `Sessions/Hosts/HostBrowser.cs` ustalić granicę potwierdzenia przez launcher. Gdy launcher potwierdza jedynie wysłanie żądania lub start procesu, użyć odpowiadającego mu tekstu. Gotowość drugiego Desktop i podłączenie do hosta są osobnymi zdarzeniami. Automatyczne ponowienie po niepewnym wyniku wymaga sprawdzenia, czy proces już wystartował.
4. **Przeniesienie do innych widoków.** Po przyjęciu Session Managera kolejno objąć start powłoki w `TerminalWindow.Layout.cs`, otwieranie sesji w `Workspaces/Catalog`, odtwarzanie w `Workspaces/Snapshots`, zapisy limitów w `Resources/Budgets` oraz przycisk Earlier w `Terminal/Search/TerminalSearchPanel.cs`. Dialogi używają tego samego wskaźnika wewnątrz `AlDialogHost`, pozostawiając mu fokus i obsługę Escape. Przewijanie terminala i jego strumień danych zachowują własny cykl działania.

## Odbiór

- Rozszerzyć `tests/Unit/Apps/AL.Desktop.Tests/HostListPresenterChecks.cs` o pierwsze ładowanie, odświeżenie z zachowaniem danych, błąd i ponowienie, zniknięcie hosta, podwójne kliknięcie, ponowne użycie PID oraz spóźniony wynik po zamknięciu. Sterować zakończeniem operacji z testu bez czekania na rzeczywisty zegar.
- W `tests/Integration/Desktop/DesktopDpi/` sprawdzić, czy stan należy do właściwego przycisku, wysokość i szerokość pozostają stabilne, a przewijanie, Close i nawigacja działają zgodnie z zakresem blokady. Pokryć osiem motywów, przełączenie motywu przy trwającej pracy, 100–200% DPI, dłuższe etykiety i dostępne nazwy.
- Na Windows sprawdzić osobno pierwszy odczyt, Refresh z wynikami, uruchomienie drugiego Desktop, timeout i zamknięcie dialogu w trakcie. Porównać komunikaty z rzeczywistymi wynikami launchera i upewnić się, że działające terminale pozostają dostępne. Do prób użyć oddzielnych hostów testowych.
