# AL Desktop — odpowiedzialność za preferencje i pilotaż MVVM

**Decyzja do zatwierdzenia.** Pierwsza zmiana powinna chronić dane przy zapisie preferencji. Dopiero po jej odbiorze można zmierzyć, czy wyodrębnienie modelu widoku upraszcza testowanie. W kopii roboczej badania wystarczyła korekta trzech miejsc w dotychczasowym przepływie. Zmiany produkcyjne pozostają propozycją.

## Próba porównawcza

Porównaliśmy trzy warianty Desktop w trybie zarządzanym .NET 10 na Windows, z Avalonia Headless 11.3.8. Każdy przebieg miał dwa okna diagnostyczne `TerminalWindow(true)` w klasycznym cyklu życia aplikacji, osobny GUID i katalog tymczasowy. Skrypt powiela osiem projektów do nowego podkatalogu `artifacts/settings-research-*`. Projekt DesktopDpi zapewnia dostęp do typów wewnętrznych. Próba otwiera ustawienia przez metodę `OpenSettingsAsync` i przełącza pola zdarzeniami myszy w kontrolkach. Nie uruchamia powłoki.

Z korzenia repozytorium na Windows z SDK .NET 10 i zależnościami DesktopDpi uruchom poniższe przebiegi. Trzeci wymaga również toolchainu Windows Native AOT.

```powershell
rtk proxy python -B docs/evidence/REPO-ARCHITECTURE/Settings/probe.py
rtk proxy python -B docs/evidence/REPO-ARCHITECTURE/Settings/probe.py --candidate
rtk proxy python -B docs/evidence/REPO-ARCHITECTURE/Settings/probe.py --toolkit
```

[Uruchamianie](../evidence/REPO-ARCHITECTURE/Settings/probe.py) · [Scenariusz](../evidence/REPO-ARCHITECTURE/Settings/Probe.cs.txt) · [Eksperymentalna modyfikacja kopii](../evidence/REPO-ARCHITECTURE/Settings/candidate.py) · [Wynik bazowy](../evidence/REPO-ARCHITECTURE/Settings/baseline.txt) · [Wynik wariantu](../evidence/REPO-ARCHITECTURE/Settings/candidate.txt)

Maska oznacza ukryte pola. Folder ma wagę 1, Git 2, CPU 4, pamięć 8. Trójka oznacza odpowiednio wynik `Store.Read()`, stan kontrolek w A i stan kontrolek w B.

| Krok w jednym przebiegu | Stan obecny | Wariant w kopii |
|---|---|---|
| Otwarcie, motyw Midnight, pwsh | 0 / 0 / 0 | 0 / 0 / 0 |
| Kliknięcie CPU przy zajętej blokadzie pliku | 0 / 0 / 0, komunikat | 0 / 0 / 0, komunikat |
| Powtórzenie po zwolnieniu blokady | 4 / 4 / 4 | 4 / 4 / 4 |
| Osobny zapis przez API magazynu dodaje Git i ustawia cmd | 6 / 4 / 4 | 6 / 4 / 4 |
| W A ukryj pamięć | **12 / 12 / 12**, wraca Git | **14 / 14 / 14**, Git nadal ukryty |
| Ukryj okno B, w A ukryj folder, pokaż B | **13 / 13 / 12**, B ma stary stan | **15 / 15 / 15** |
| Podstaw plik v2 z polem future, w A przełącz CPU | 9 / 9 / 9, plik zastąpiony, brak komunikatu | 0 / 15 / 15, ostrzeżenie, wszystkie bajty v2 zachowane |

W ostatnim wierszu 0 pochodzi z awaryjnych wartości zwracanych przez odczyt nieobsługiwanej wersji. Próba porównuje także wszystkie bajty przed kliknięciem i po nim. Obecny zapis zmienił motyw na Carbon i usunął powłokę oraz pole future. Poprzedni krok z osobnym zapisem cmd potwierdza, że utracona zmiana Git dotyczy wspólnej maski. Samo odczytanie bieżącego dokumentu pod blokadą chroni inne pola.

**Granice próby.** Pierwszą próbę z zapisem w tym samym procesie odtworzyliśmy z osobnym procesem .NET. Rodzic czeka na zakończenie drugiego procesu i klika dopiero potem. Błąd występuje także przy całkowicie uporządkowanych zapisach. Jednoczesnych zapisów dwóch procesów nie obciążaliśmy w tej próbie. Ukrycie oznacza `Hide()` i `Show()`. Dalszej kontroli wymaga występowanie tego scenariusza w normalnej nawigacji. Pierwszy eksperyment techniczny z `SetupWithoutStarting()` zwracał zero zarejestrowanych okien i uruchamiał lokalną ścieżkę zastępczą. Dlatego właściwy scenariusz wymaga dokładnie dwóch okien w `lifetime.Windows`. Wariant łączy trzy poprawki i sprawdza skutki całego zestawu. Powyższa próba mierzy spójność stanu i zachowanie danych w wersji zarządzanej. Poniżej opisano dodatkowy wariant MVVM i osobny test kodu natywnego.

## Czy MVVM zmienia wynik

Każdy z trzech przebiegów sprawdza jeszcze uszkodzony JSON, dokument o wielkości 16 385 bajtów i 128 kombinacji. Dla każdej z 16 masek na dysku, czterech pól i dwóch wartości docelowych kontrolki A są celowo przestawiane tak, jakby wszystkie pozostałe pola były widoczne. Kliknięcie myszy ma zmienić tylko zadane pole. Test powtarza tę samą intencję po ponownym ustawieniu nieaktualnego widoku. Sprawdza maskę na dysku i w obu oknach, motyw, powłokę i brak błędu odczytu. Przy trzech pozostałych polach istnieje osiem kombinacji. Pełny zapis z widoku daje właściwy wynik tylko dla jednej z nich. **16/128 to pokrycie skonstruowanej macierzy**, z tego pomiaru nie wynika częstość występowania błędu u użytkowników.

| Wariant | Pierwsze ustawienie | Powtórzenie | Zachowane v2 / uszkodzony / za duży |
|---|---:|---:|---|
| Obecny Desktop | 16/128 | 16/128 | nie / nie / nie |
| Zmiana kontraktu zapisu i propagacji | 128/128 | 128/128 | tak / tak / tak |
| Ta sama zmiana plus [CommunityToolkit.Mvvm 8.4.0](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.0) | 128/128 | 128/128 | tak / tak / tak |

[Wariant z generatorami](../evidence/REPO-ARCHITECTURE/Settings/toolkit_trial.py) · [Wynik Toolkit](../evidence/REPO-ARCHITECTURE/Settings/toolkit.txt). W tej kopii `SettingsView` wysyła intencję do wygenerowanego `ToggleCommand`. Po udanym zapisie `Hidden` odzwierciedla potwierdzoną maskę. Odmowa wywołuje powiadomienie przywracające widok. Ten sam wynik dała prostsza obsługa przez zdarzenie C#. Zachowano część dotychczasowej synchronizacji przez `hiddenFooter` i `RefreshSettingsView`. Przed wdrożeniem S4 trzeba usunąć podwójne źródło stanu oraz sprawdzić odpinanie widoku.

Oba warianty poprawki opublikowaliśmy bezpośrednio przez `dotnet publish` z opcjami Release, win-x64, PublishAot i IlcTreatWarningsAsErrors. Rozmiary samego EXE wyniosły 25 052 672 oraz 25 067 520 bajtów. Różnica 14 848 bajtów obejmuje model, użyte elementy biblioteki i dodatkową ścieżkę diagnostyczną. Pojedyncze publikacje nie pozwalają przypisać całej różnicy pakietowi. W drugiej kopii `--verify-commands` uruchamia w pliku natywnym polecenie z podstawionym zapisem, sprawdza sukces, odmowę, dwie notyfikacje i zachowanie ostatniej wartości. Nie uruchamia okien. Scenariusze wielookienkowe wykonano w Avalonia Headless na .NET zarządzanym. Nie badano AXAML, wejścia ConPTY, czasu startu ani pełnej dystrybucji R02. [Generatory Toolkit](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/generators/overview) · [Avalonia Headless](https://docs.avaloniaui.net/docs/testing/setting-up-the-headless-platform)

## Gdzie ginie informacja

1. [SettingsView.FooterOptions](../../src/AL.Desktop/SettingsView.cs#L45) odczytuje wszystkie checkboxy przy każdym kliknięciu. Zmiana jednego bitu staje się pełną maską, więc odbiorca traci informację o intencji użytkownika. `SetFooter` aktualizuje kontrolki programowo, obsługa przez `Click` chroni przed ponownym zapisem.
2. [ChangeFooter](../../src/AL.Desktop/TerminalWindow.Settings.cs#L21) zastępuje całą maskę, a po sukcesie informuje wynik [OpenSessionWindows](../../src/AL.Desktop/TerminalWindow.SessionTabs.cs#L138). Ten filtr wyklucza ukryte okna i służy też nawigacji. Rozszerzenie jego zakresu globalnie zmieniłoby zachowanie pozostałych funkcji.
3. [DesktopPreferencesStore.Update](../../src/AL.Desktop/DesktopPreferencesStore.cs#L69) tworzy blokadę, czyta plik, sprawdza wynik modyfikacji i podmienia plik tymczasowy. `Read().Preferences` gubi ostrzeżenie. Wersja nieobsługiwana i uszkodzony JSON mogą więc zamienić się przy kolejnym zapisie w poprawne dane domyślne. Dotyczy też [motywu](../../src/AL.Desktop/TerminalWindow.Settings.cs#L88), [profilu](../../src/AL.Desktop/TerminalWindow.Profiles.cs#L76), [domeny](../../src/AL.Desktop/TerminalWindow.Domains.cs#L240) i [skrótów](../../src/AL.Desktop/TerminalWindow.AlcShortcuts.cs#L83).
4. [SaveDesktopPreferences](../../src/AL.Desktop/TerminalWindow.Settings.cs#L61) wykonuje całą operację synchronicznie, w tym `Flush(flushToDisk: true)`. To potencjalny koszt obsługi kliknięcia. Przyczyny opóźnień wyświetlania terminala trzeba mierzyć oddzielnie. [Testy magazynu](../../tests/Unit/AL.Desktop.Tests/DesktopPreferencesChecks.cs) obejmują awarię podmiany, blokadę i odczyt uszkodzonych danych. Próba rozszerza je o późniejszy zapis, zmianę pojedynczego pola z nieaktualnego widoku oraz stan ukrytego okna.

## Kontrakt docelowy i kolejność zmian

| Krok | Plik i odpowiedzialność | Warunek odbioru |
|---|---|---|
| S1 | `DesktopPreferencesStore.cs` zwraca typowany wynik odczytu Missing, Valid, Invalid lub Unsupported. Przy zapisie ponownie czyta pod blokadą. Tylko Missing i Valid pozwalają modyfikować dokument. Wynikiem sukcesu jest rzeczywiście zapisany rekord. | Sprawdzić brak pliku, starą v1 bez HiddenFooter, błędny JSON, plik >16 KiB, nieznaną wersję i niedostępny plik. Po odmowie porównać bajty, pokazać przyczynę i drogę do bezpiecznego odzyskania. |
| S2 | `SettingsView.cs` emituje parę pole i docelowa widoczność. `TerminalWindow.Settings.cs` stosuje tę zmianę do aktualnego rekordu pod blokadą i propaguje zapisany wynik. | Każdy z czterech bitów w 16 maskach, włączenie i wyłączenie, 128 kombinacji. Powtórzenie tej samej komendy jest idempotentne. Konflikt tego samego pola wygrywa ostatni udany zapis. |
| S3 | `TerminalWindow.Settings.cs` rozsyła zmianę do okien danej instancji aplikacji, w tym ukrytych. Pomija zamykane. Opcjonalnie ukryte okno ponownie odczytuje stan przy aktywacji. | Sprawdzić dwa widoczne okna, Hide/Show, ponowne otwarcie widoku i zakończenie jednego okna. Jedno kliknięcie ma wywołać jeden zapis. Zachować filtr okien Eksploratora. |
| S4 | `Settings/Footers/FooterSettingsViewModel.cs` oraz `Settings/Footers/FooterItems.cs` wewnątrz AL.Desktop. Model zna potwierdzoną maskę, błąd i metodę zmiany. Widok zna kontrolki, kolory oraz fokus. Punkt kompozycji w `BuildSettingsView` przekazuje operację zapisu i wiąże aktualizację. | Logika zmiany, błędu i ponowienia działa w teście bez inicjalizacji Avalonia. Połączenie z kontrolkami potwierdza DesktopDpi. Odbiór obejmuje opublikowaną aplikację, wznowienie i pomiar wejścia. |

W S4 warto porównać prosty obiekt prezentacji z jednym zdarzeniem zmiany całego rekordu oraz wariant z generatorem CommunityToolkit po usunięciu podwójnej synchronizacji. Rozstrzygają liczba powtórzonych miejsc aktualizacji, testowalność bez UI, ostrzeżenia trim/AOT i rozmiar publikacji. Pojedynczy warunek walidacji nie uzasadnia osobnego projektu. Ukrycie kilku wywołań za jednym interfejsem o rozmiarze całego okna utrudniłoby kontrolę zależności. Wystarczy operacja ustawienia widoczności i wynik zapisu.

Zmianę S4 można wycofać niezależnie od S1–S3. Do asynchronicznego zapisu przechodzić po pomiarze kliknięcie → odświeżenie przy normalnym i obciążonym dysku. Wówczas kolejkę udostępnić wszystkim zapisom preferencji w aplikacji, serializować modyfikacje jednego pliku i odrzucać spóźnione aktualizacje zamkniętego widoku. Anulowanie widoku po podmianie pliku wymaga rozgłoszenia sukcesu pozostałym oknom. Dla uszkodzonych dokumentów opcję naprawy lub resetu poprzedzić osobną, świadomą decyzją użytkownika.

## Częstotliwość zmian i dalsze kandydatury

- Widoczność stopki jest preferencją. [PaneFooter.SampleAsync](../../src/AL.Desktop/PaneFooter.cs#L132) ma osobne życie związane z generacją hosta i ID terminala. Trzyma poprzednią próbkę CPU i odrzuca spóźnione odpowiedzi. Model ustawień nie powinien subskrybować klatek terminala.
- [TerminalWindow.Folders](../../src/AL.Desktop/TerminalWindow.Folders.cs#L10) co dwie sekundy wywołuje próbkowanie i oddzielnie zbiera katalogi dla aktywnych terminali z prawem zapisu. Widoczność etykiety ścieżki i prawo do zapisu podpowiedzi katalogu to dwie decyzje. Przy migracji zachować ostrożniejszy odczyt promptu do odzyskiwania oraz opcję zawijania wyłącznie do prezentacji.
- Dodatkową próbę przeprowadziliśmy dla [ShowManagerAsync](../../src/AL.Desktop/TerminalWindow.Manager.cs#L19). Ma już punkt podstawienia listy hostów. Testować opóźnione odświeżenie, zamknięcie dialogu podczas odczytu, niedostępny host i ponowną weryfikację hosta przy kliknięciu. Składanie kontrolek i fokus należą do warstwy widoku.
- [TerminalView](../../src/AL.Desktop/TerminalView.cs) i [TerminalPainter](../../src/AL.Desktop/TerminalPainter.cs) obsługują wejście i renderowanie. Zmiany ich wydajności mierzyć osobno, z tym samym strumieniem PTY i liczbą paneli. Dodatkowy model dla każdej komórki ekranu wnosi koszt bez związku z próbą ustawień.

## Session Manager

Rozszerzyliśmy porównanie na prawdziwy dialog [ShowManagerAsync](../../src/AL.Desktop/TerminalWindow.Manager.cs#L19). W trybie zarządzanym Avalonia Headless podstawiliśmy wyłącznie funkcję wczytania listy. Zamykanie dialogu jest obsługiwane przez [AlDialogHost](../../src/AL.Desktop/AlDialogHost.cs) i przycisk Close. Nowy dialog trafia na błąd, potem poprawnie wczytuje listę trzech hostów po kliknięciu Refresh. Następnie kończy się pierwotny odczyt. W osobnym przebiegu po zamknięciu pojawia się spóźniony wyjątek. Próba zachowuje odniesienie do poprzedniego pola tekstowego, żeby wykryć jego modyfikację po odłączeniu.

| Wariant | Spóźniony sukces zmienia starą kontrolkę | Spóźniony błąd zmienia starą kontrolkę | Ponowienie, trzy rodzaje akcji i stan nowego dialogu |
|---|---|---|---|
| Obecny | tak | tak | poprawne |
| Warunek IsAlDialogOpen przy wyniku, błędzie i w finally | nie | nie | poprawne |
| Osobny HostList z jednym zdarzeniem i odpięciem widoku | nie | nie | poprawne |
| Taki sam rekord stanu, ObservableProperty i RelayCommand | nie | nie | poprawne |

[Wyniki](../evidence/REPO-ARCHITECTURE/Manager/results.txt) · [Scenariusz](../evidence/REPO-ARCHITECTURE/Manager/Manager.cs.txt) · [Przygotowanie wariantów](../evidence/REPO-ARCHITECTURE/Manager/manager.py)

```powershell
foreach ($mode in 'baseline','guard','plain','toolkit') {
    rtk proxy python -B docs/evidence/REPO-ARCHITECTURE/Manager/manager.py $mode
}
```

**Decyzja.** Na obecnym ekranie wystarczy kontrola czasu życia dialogu. Gdy stan trzeba będzie testować niezależnie od Avalonia, obiekt prezentacji z jednym rekordem i zdarzeniem będzie prostym następnym krokiem. Wariant Toolkit ma sens przy wielu zależnych właściwościach, filtrowaniu i kilku poleceniach. W prototypie z jednym rekordem nadal potrzebuje subskrypcji i jawnego odpięcia. Wyniki nie uzasadniają narzucenia biblioteki całemu Desktop.

Zmiana odłączonego pola nie wpłynęła na nowy dialog. Próba nie dowodzi wycieku pamięci, nie mierzy czasu życia PowerShella ani nie potwierdza anulowania pracy. Żaden wariant nie otwiera hosta. Odświeżanie jest wyłączone w trakcie odczytu. Współbieżne odświeżenia tego samego dialogu to scenariusz przyszłej zmiany interakcji. Przy podłączeniu zachować weryfikację w [run.ps1](../../run.ps1#L23). [HostEntry](../../src/AL.Desktop/HostBrowser.cs#L8) zawiera PID, opis, listę powłok i flagę dostępności. Przy testach ponownego użycia PID sprawdzić, czy trzeba przesyłać także czas startu wybranego procesu i tożsamość instalacji. Samo odświeżenie listy nie rozstrzyga, czy to nadal proces wskazany wcześniej przez użytkownika.
