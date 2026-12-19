# Zasady pracy nad AL’s Terminal

- Write every new or updated README entirely in English, including headings, table labels, captions, and comments in examples. Preserve literal commands, identifiers, and required test data.

- Przy wspólnych iteracjach AL i ENTAGLE zacznij od [roadmapy](docs/ROADMAP.md) i ostatniego raportu. Używaj wspólnego ID iteracji, oceniaj bramki projektów oddzielnie i zapisuj następny krok.

- Stosuj SOLID, szczególnie SRP, w każdym kodzie, także w prototypach, narzędziach i testach. Przy przeglądzie sprawdź niezależne powody zmian i kierunek zależności. Przykłady zawiera [START.MD §12.5](START.MD).
- AL jest produktem i miejscem badania oraz wdrażania nowych rozwiązań. Oceniaj je na konkretnym zadaniu AL. Zapisuj stan bazowy, wyniki, ograniczenia i decyzję o dalszym użyciu.
- Przy pracach nad SoftwareGraph korzystaj z istniejącej architektury ENTAGLE i [planu pilotażu](docs/SOFTWAREGRAPH.md). Oddzielaj propozycje, wdrożenia i wyniki pomiarów.

## Każde delegowanie pracy

- Każdy przydział musi zawierać pełny kontekst wykonawczy zadania. Uwzględnij stan bazowy i cel, ścieżki i symbole wejściowe, źródło wymagań lub wzorzec widoku, zależności, granice własności, uzgodnione interfejsy, komendy weryfikacji i kryteria odbioru. Przekazuj od razu ustalenia z wcześniejszej analizy, aby wykonawcy mogli rozpocząć pracę bez ponownego przeszukiwania repozytorium.

## Tryb /goal

- Przy każdym `/goal` prowadzący pełni rolę koordynatora. Limit to 4 agentów łącznie z prowadzącym. Tylko prowadzący deleguje zadania.
- Podziel cel na małe, sprawdzalne zadania. Dobierz wykonawców do trudności, ryzyka i niezależności prac. Korzystaj z najmniejszego wystarczającego zespołu. Przy małym celu deleguj np. niezależną kontrolę. Krótko przedstaw role i istotne zmiany składu.
- Uruchamiaj niezależne prace równolegle. Zachowuj izolację prób takich jak EVAL/01.
- Wszyscy używają RTK do poleceń powłoki. W repozytoriach z indeksem `.codegraph/` zaczynaj analizę kodu od CodeGraph. Dobieraj zapytania do zadania. Synchronizuj tylko nieaktualny indeks. Utworzenie nowego indeksu pozostaw użytkownikowi.
- Minimalizuj czas i zużycie tokenów przy zachowaniu kryteriów jakości. Ogranicz powtórne odczyty, rozmiar logów i raportów. Wykonawcy zwracają wynik, dowód i otwarte ryzyka.
- Prowadzący sprawdza pracę każdego agenta, weryfikuje zmiany i wyniki testów, zleca lub wykonuje poprawki, integruje całość i sprawdza kryteria celu przed zamknięciem.
