# Przeniesienie makiety AL do Avalonia

[Makieta HTML](../mockups/index.html) · [Reguły i zakres makiety](../mockups/README.md) · [Graf implementacji AL i SoftwareGraph](IT-0011C-IT-0024.md) · [Weryfikacja](../VALIDATION.md)

[G1 · odebrana na Windows x64](../evidence/AVALONIA-G1/results.md). Punkt wznowienia to [plan wykonawczy M4–M9 i G2](AVALONIA-G2.md) z przydziałem, mapą kodu, poleceniami i macierzą odbioru.

Makieta wyznacza wygląd, nawigację i zachowania do uzgodnienia. Natywny host AL rozstrzyga o sesjach, prawie do pisania, wyniku polecenia i faktycznych limitach. Model danych i symulacje makiety służą do przygotowania scenariuszy odbioru. Pierwszą dostawą jest działająca karta PowerShell w nowej ramie okna.

## Graf zależności

```mermaid
flowchart TD
    M0["M0 · Wersja makiety, pomiar obecnego AL i mapa operacji"]
    M1["M1 · Motywy, typografia, odstępy, ikony i stany"]
    M2["M2 · Rama okna, pasek kart, pusty ekran i pasek stanu"]
    M3["M3 · Jedna karta PowerShell podpięta do rzeczywistej sesji"]
    G1{"G1 · Używalne okno z jedną kartą"}

    M0 --> M1 --> M2 --> M3 --> G1

    subgraph U["Działający pulpit Windows"]
        M4["M4 · Karty, podziały, zmiana rozmiaru i nawigacja"]
        M5["M5 · Przegląd sesji i inspektor"]
        M6["M6 · Dwa okna, prawo do pisania, odłączenie i powrót"]
        M7["M7 · Paleta, Commands, historia i wyszukiwanie w terminalu"]
        M8["M8 · Motywy, profile, skróty i ustawienia"]
        M9["M9 · Zapis i odtworzenie układów"]
        G2{"G2 · Pulpit do codziennej pracy"}
        M4 --> M6
        M5 --> M6
        M4 --> M9
        M6 --> G2
        M7 --> G2
        M8 --> G2
        M9 --> G2
    end

    G1 --> M4
    G1 --> M5
    G1 --> M7
    G1 --> M8

    subgraph F["Zasoby, narzędzia i rozszerzenia"]
        M10["M10 · Resources z telemetrią i limitami dostępnymi na hoście"]
        M11["M11 · Agents, wykrywanie, zatwierdzenie i uruchamianie CLI"]
        M12["M12 · Extensions, worker i nowa karta dostawcy"]
        B1["B1 · R04 · Budżety globalne i domenowe"]
        B2["B2 · R06 i R07 · Zweryfikowany adapter i kontrakt wznowienia"]
        M13["M13 · Edycja budżetów globalnych i domenowych"]
        M14["M14 · Jawne wznowienie, wynik nieznany i AutoResume"]
        G3{"G3 · Funkcje Windows zweryfikowane osobno"}
        M10 --> M13
        B1 --> M13
        M11 --> M14
        M9 --> M14
        B2 --> M14
        M10 --> G3
        M11 --> G3
        M12 --> G3
        M13 -.-> G3
        M14 -.-> G3
    end

    M5 --> M10
    M6 --> M10
    M7 --> M10
    M4 --> M11
    M4 --> M12
    G2 --> G3

    subgraph X["Widoki zależne od osobnego backendu"]
        B3["B3 · IT-0018 · Rejestr możliwości, zatwierdzanie, MCP i audyt"]
        M15["M15 · Ask AL, Rules, Agent access i Event log"]
        B4["B4 · IT-0019 · Kontrakt i środowisko PULSE"]
        M16["M16 · Labs"]
        B5["B5 · IT-0020 · Obsługiwane protokoły i zdalne uprawnienia"]
        M17["M17 · Connections i zdalna obserwacja lub kontrola"]
        B6["B6 · IT-0021 · macierz platform i adapter Linux"]
        M18["M18 · Zachowanie pulpitu na każdej wspieranej platformie"]
        D1{"D1 · Decyzja produktowa o Activity"}
        M19["M19 · Opcjonalnie Activity, prywatność i historia"]
        B3 --> M15
        B4 --> M16
        B5 --> M17
        B6 --> M18
        D1 -->|Przyjęte do zakresu| M19
    end

    M7 --> M15
    M6 --> M17
    M10 --> M15
    M12 --> M16
    M15 --> M16
    G2 --> M18
    G2 -.-> D1
    M15 -.-> M19

    G3 --> D2{"D2 · Zakres wydania i macierz wsparcia"}
    M15 -.-> D2
    M16 -.-> D2
    M17 -.-> D2
    M18 -.-> D2
    M19 -.-> D2
    D2 --> G4{"G4 · Odbiór paczki i decyzja o publikacji"}
```

Linia ciągła oznacza wymagany poprzednik. Linia przerywana oznacza bramkę dla funkcji, jeśli wchodzi ona do ocenianego zakresu wydania. Nie zmienia to kolejności zależności R04–R10 w [głównym grafie projektu](IT-0011C-IT-0024.md). G3 można odebrać dla działających funkcji Windows, z osobnym stanem M13 i M14. G4 nie może zaliczyć funkcji włączonej do wydania bez dowodu z jej gałęzi.

## Karty pracy i kryteria odbioru

| Węzeł | Zakres | Dowód odbioru |
| --- | --- | --- |
| M0 | Zapisać wersję makiety, scenariusze i widoki referencyjne. Dopasować akcje do metod klienta i hosta. Oznaczyć każdą jako obsługiwaną, częściową lub zależną od backendu. | Mapa akcji zawiera wejście, uprawnienie, zmianę stanu, komunikat po odmowie i próbę odbioru. Jest punkt wznowienia SoftwareGraph. |
| M1 | Oprzeć style Avalonia na istniejącym `TerminalTheme`. Przenieść tokeny kolorów, typografii, odstępów, stanów fokusu i interakcji. | Osiem motywów daje czytelne stany zaznaczenia, obserwatora, błędu i rozłączenia. Czysty i roboczy ekran są porównane z makietą. |
| M2 | Złożyć górny pasek kart, obszar pracy i dolny pasek celu wejścia. Obsłużyć pierwsze uruchomienie, maksymalizację, pełny ekran i powrót do wcześniejszego rozmiaru. | Pusty ekran i działająca karta są używalne myszą i klawiaturą przy głównych rozmiarach okna. Pasek demonstracyjny pozostaje częścią HTML. |
| M3 | Przez istniejące `TerminalWindow`, `WorkspaceTabs` i `SessionController` utworzyć rzeczywistą kartę PowerShell. Zachować terminal, transport i właściciela sesji. | Polecenie i Unicode trafiają do właściwej sesji. Karta reaguje na resize. Zamknięcie widoku i powrót zachowują PID, a zakończenie sesji usuwa proces. |
| M4 | Podziały paneli, zamiana miejsc przez przeciąganie, zmiana rozmiaru, przeniesienie panelu do karty lub okna oraz nawigacja klawiaturą. | Przestawienie oraz zmiana rozmiaru widoku zachowują właściwą sesję. Sprawdzone są skróty i małe okno. |
| M5 | Włączany przegląd sesji z domenami i inspektor z tożsamością, PID, uprawnieniami i stanem pomiarów. | Obserwacja, odłączenie, utrata łączności i zakończenie mają odrębne komunikaty. Nieznane dane są widoczne jako nieznane. |
| M6 | Obserwacja w drugim oknie, jawne przejęcie, obsługa starej epoki i różnica między zamknięciem widoku a końcem sesji. | Dwa okna wskazują jednego piszącego, stary klient traci możliwość zapisu i resize, a niezależna sesja działa dalej. |
| M7 | Paleta, Commands i wyszukiwanie w buforze terminala. Jawny cel wejścia, podgląd efektu, zatwierdzenie i historia obsługiwanych operacji. | Otwarcie nakładki nie zmienia siatki terminala. Escape oddaje fokus. Anulowanie nie wywołuje operacji. Aktualne uprawnienia są sprawdzane przy wykonaniu. |
| M8 | Ustawienia wyglądu, profili, domyślnej domeny i klawiszy, ze zdefiniowanym zakresem zapisu. | Zmiana globalna, profilowa lub dla panelu ma jawny zakres. Kolizja skrótu jest odrzucona. Domyślna powłoka dotyczy nowej karty. |
| M9 | Użyć obecnego SQLite i planu odtworzenia. Podgląd układu, odtworzenie całości lub panelu, placeholder po utracie procesu. | Żywy proces jest ponownie podpięty. Brak procesu daje placeholder. Awaria zapisu chroni ostatnią poprawną kopię. Migawka nie przechowuje treści terminala. |
| M10 | Resources i pomiary inspektora. Rozróżnić żądany limit, limit potwierdzony przez system i bieżące zużycie. Użyć dostępnych operacji sesji i domen. | Obserwator nie zmienia limitu CPU także przez Commands. Brak telemetryki nie jest zerem. UI nie przypisuje Windows limitu niepotwierdzonego przez backend. |
| M11 | Wykrywanie Agentów, akceptacja konkretnego pliku i podgląd uruchomienia. Zmiana pliku wymaga ponownego zatwierdzenia. | Podgląd pokazuje tożsamość, katalog, argumenty i domenę. Odmowa lub zmiana odcisku nie uruchamia programu. |
| M12 | Extensions z rejestracją metadanych, uprawnieniami, stanami workera i jawnym otwarciem karty dostawcy. | Rejestracja nie uruchamia procesu. Worker i karta dostawcy mają odrębne akcje. Brak zgody jest odrzucony. Zamknięcie sesji sprząta przypisany proces. |
| M13 | Dodać edycję i porównanie budżetu globalnego oraz domenowego po B1. Uzgodnić limity, pauzę przyjęć i zachowanie w trybie idle lub burst. | Limity po zmianie zgadzają się z odczytem hosta. Przeciąganie najpierw podgląda. Anulowanie, utrata połączenia i przekroczenie warunków przyjęcia pozostawiają poprzedni stan. |
| M14 | Po B2 podpiąć jawne wznowienie i reguły AutoResume. Uzgodnić przyczyny odmowy, brak potwierdzenia, nieznany wynik i ochronę przed powtórzeniem. | Odpowiedź odpowiada tej samej próbie i źródłowej sesji. Timeout nie wznawia drugi raz. Układ odtwarza się samodzielnie, a automatyczny start istnieje wyłącznie dla uprzednio zatwierdzonej i zweryfikowanej polityki. |
| M15 | Ask AL jako plan i zgoda, Rules korzystające z tych samych możliwości, Agent access i Event log. | Plan w widoku odpowiada wykonywanym operacjom. Zmiana dostępu unieważnia oczekującą zgodę. Reguła nie wykonuje samodzielnie operacji wymagającej człowieka. Audyt zapisuje decyzję bez treści terminala. |
| M16 | Labs po B4, z przyjęciem zlecenia, postępem, anulowaniem i referencją wyniku. | Sprawdzony PULSE. Rozłączenie nie zamienia nieznanego stanu w wykonany wynik i nie przesyła zlecenia ponownie. |
| M17 | Connections po B5. Osobno sprawdzić każdy protokół, zmianę tożsamości hosta, anulowanie transferu i odłączenie zdalnej kontroli. | Rejestrowana jest decyzja zaufania, odmowa blokuje połączenie, a utrata zdalnego klienta zwalnia jego prawo do pisania bez kończenia lokalnej sesji. |
| M18 | Powtórzyć ścieżki terminala i odzyskiwania na dostępnych platformach. Mierzyć różnice w kontroli zasobów. | Macierz per system obejmuje wejście, resize, odłączenie, odtworzenie, limity, skróty i podstawową dostępność. Nieprzebadana platforma ma jawny stan. |
| M19 | Jeśli D1 zatwierdzi Activity, rozdzielić klasyfikację, wyjaśnianie, historię i propozycje limitów. | Użytkownik może poprawić klasyfikację, wyłączyć ją i usunąć dane. Słaby sygnał pozostaje nieokreślony. Zmiana limitów przechodzi przez te same kontrole co Commands. |

## Bramki i praca równoległa

| Bramka | Warunek przejścia |
| --- | --- |
| G1 | Publikacja Windows, działający PowerShell w jednej karcie, poprawne odłączenie i ponowne podłączenie, maksymalizacja i pełny ekran. Porównanie widoku z makietą oraz pełna regresja paczki Windows. |
| G2 | Codzienny przepływ z dwoma oknami i wieloma sesjami. Zmiana fokusu, podziały, nakładki, migawki, utrata uprawnień, dostępność z klawiatury oraz pomiar przy różnych rozmiarach i skalowaniu. |
| G3 | Resources, Agents i Extensions sprawdzone na rzeczywistym hoście. Widok odróżnia możliwość dostępną, brak uprawnień, brak obsługi i nieznany wynik. Dodatkowe funkcje z M13 i M14 mają własne raporty, jeżeli są włączone. |
| G4 | Lista funkcji i wspieranych platform jest zgodna z dowodami. Wymagane są regresja, ponowne podłączenie po aktualizacji, odtwarzanie danych, uprawnienia, dostępność i sprawdzenie opublikowanej paczki według [bramek projektu](IT-0011C-IT-0024.md). |

Po G1 można rozdzielić trzy niezależne obszary. Jeden wykonawca pracuje nad layoutem i kartami, drugi nad panelem poleceń, trzeci nad przeglądem i inspektorem. Prowadzący odpowiada za wspólne powiązania z sesją, integrację i odbiór. Pliki kompozycji okna mają jednego właściciela podczas danej iteracji. Kolejny przydział opiera się na faktycznie dostępnych zależnościach.

Na każdej bramce zapisujemy wersję makiety, zmianę w aplikacji, wyniki pozytywne i odmowy, plik dowodów, wspierany zakres i następny krok. Sprawdzamy bieżący punkt SoftwareGraph przed przekazaniem kolejnego zadania. Testy lokalne uruchamiamy podczas implementacji, a zamknięcie bloku wymaga [pełnej regresji paczki](../VALIDATION.md).

## Pierwsza kolejka wykonawcza

1. **M0** — przypiąć aktualną wersję makiety. Spisać operacje pierwszego okna i wykonać zrzuty referencyjne.
2. **M1** — wprowadzić współdzielone tokeny wizualne, przełączane obecnym mechanizmem motywów.
3. **M2** — złożyć ramę oraz nawigację pustego i aktywnego okna.
4. **M3 i G1** — uruchomić faktyczną sesję PowerShell, przejść od wejścia i resize do odłączenia, ponownego podłączenia i zakończenia. Opublikować paczkę testową oraz zachować raporty.
