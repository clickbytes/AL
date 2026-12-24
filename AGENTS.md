# Zasady pracy nad AL’s Terminal

Zacznij od [architektury](docs/ARCHITECTURE.md), [README](README.md), [integracji ModuleApps](docs/MODULEAPPS.md) lub [roadmapy produktu](ROADMAP.md), zależnie od zadania. [START.MD](START.MD) to pierwotna, obszerna specyfikacja (106 KB). Czytaj ją tylko po konkretny paragraf. Narzędzia SoftwareGraph używają jej jako wejścia, więc jej nie edytuj.

## CodeGraph i RTK

- Od pierwszego polecenia w każdym zadaniu używaj `rtk proxy <polecenie>` do wszystkich poleceń powłoki, również przy weryfikacji. Zasada obowiązuje w zwykłych zadaniach, w trybie `/goal` i przy delegowaniu.
- Jeśli repozytorium ma indeks `.codegraph/`, zacznij analizę kodu od CodeGraph, przed wyszukiwaniem tekstu i odczytem źródeł. Wracaj do grafu podczas pracy, gdy sprawdzasz symbole, wywołania, zależności lub zasięg zmian. Polecenia CLI uruchamiaj przez `rtk proxy codegraph …`.
- Synchronizuj wyłącznie istniejący, nieaktualny indeks. Jeśli indeksu nie ma, korzystaj z narzędzi repozytorium przez `rtk proxy`. Utworzenie indeksu pozostaw użytkownikowi.

- Write every new or updated README entirely in English, including headings, table labels, captions, and comments in examples. Preserve literal commands, identifiers, and required test data.

- Stosuj SOLID, szczególnie SRP, w każdym kodzie, także w prototypach, narzędziach i testach. Przy przeglądzie sprawdź niezależne powody zmian i kierunek zależności. Przykłady zawiera [docs/guides/engineering.md](docs/guides/engineering.md).
- Projekt nie ma wydanej wersji. Zmieniaj formaty i komunikaty w miejscu, a starą ścieżkę usuwaj razem z jej testami i opisem. Nie dodawaj migracji, odczytu starych formatów, drugich wersji ani gałęzi dla starszego hosta lub wydania.
- AL jest produktem i miejscem badania oraz wdrażania nowych rozwiązań. Oceniaj je na konkretnym zadaniu AL. Stan bazowy, wyniki, ograniczenia i decyzję o dalszym użyciu zapisuj w issue.
- Przy pracach nad SoftwareGraph korzystaj z istniejącej architektury ENTAGLE. Oddzielaj propozycje, wdrożenia i wyniki pomiarów.

## Dokumentacja i plany

- Pliki Markdown zawierają wyłącznie dokumentację: jak AL działa, jak go zbudować, używać i testować oraz przyjęte decyzje architektoniczne (`docs/adr`). Przed dodaniem nowego pliku uzupełnij istniejący.
- Plany, podział zadań, statusy, raporty z iteracji i wyniki prób zapisuj w GitHub Issues. Większy cel opisz w epiku z podzadaniami. Każde zadanie zawiera kontekst, zakres, pliki, kryteria odbioru i sposób weryfikacji.
- Repozytorium jest publiczne. W issues i dokumentacji nie podawaj danych kont, tokenów ani prywatnych ścieżek.
- Wcześniejsze plany i raporty są w historii Git, w commicie [`0421d2d`](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/plans/README.md). Pozostałe pliki `.md` w `docs/evidence` są danymi wejściowymi skryptów, więc ich nie edytuj. W `docs/evidence` i `docs/plans` zostają tylko pliki, które czyta narzędzie, test lub projekt. Dowody usunięte w grudniu 2026 są w commicie [`c79dd51`](https://github.com/clickbytes/AL/tree/c79dd51a2599db2a6d74bb71794e55e8b8eb584f/docs/evidence). Nowych wyników tam nie dodawaj: trafiają do issue.

## Artefakty i miejsce na dysku

- Do `artifacts/` zapisuje wyłącznie `run.ps1`. Etapy testowe i eksperymenty buduj poza checkoutem, w `F:\Build\AL\<zadanie>`, ze zmiennymi `TEMP` i `TMP` na F:. Nie zostawiaj katalogów roboczych w `%TEMP%` na C:.
- Na zamknięcie iteracji uruchom `rtk proxy python -B tools/r02/prune.py` (plan, bez `--apply`) i zapisz odzyskiwalny rozmiar w issue. Kasowanie za pomocą `--apply` wykonuj tylko wtedy, gdy żaden z Twoich testów nie używa danego katalogu. Nie usuwaj katalogów z działającym hostem ani `artifacts/dsModuleApps`.
- Skrypt testowy, który tworzy katalog tymczasowy, musi go usuwać po sukcesie i zostawiać po porażce wraz z informacją, gdzie go szukać.
- Przy ręcznym uruchamianiu `publish.py` na F: z PowerShell dodaj `C:\Program Files (x86)\Microsoft Visual Studio\Installer` do `PATH` (bez tego `findvcvarsall.bat` zatruwa ścieżkę linkera komunikatem o `vswhere`), kończ `NUGET_PACKAGES` ukośnikiem i ustaw `--work-dir` na F:. Z Git Bash zmienna `ProgramFiles(x86)` nie dociera do procesów potomnych, więc używaj PowerShell.

## Każde delegowanie pracy

- Każdy przydział musi zawierać pełny kontekst wykonawczy zadania. Uwzględnij stan bazowy i cel, ścieżki i symbole wejściowe, źródło wymagań lub wzorzec widoku, zależności, granice własności, uzgodnione interfejsy, komendy weryfikacji i kryteria odbioru. Przekazuj od razu ustalenia z wcześniejszej analizy, aby wykonawcy mogli rozpocząć pracę bez ponownego przeszukiwania repozytorium.

## Tryb /goal

- Przy każdym `/goal` prowadzący pełni rolę koordynatora. Limit to 4 agentów łącznie z prowadzącym. Tylko prowadzący deleguje zadania.
- Podziel cel na małe, sprawdzalne zadania. Dobierz wykonawców do trudności, ryzyka i niezależności prac. Korzystaj z najmniejszego wystarczającego zespołu. Przy małym celu deleguj np. niezależną kontrolę. Krótko przedstaw role i istotne zmiany składu.
- Uruchamiaj niezależne prace równolegle. Zachowuj izolację prób takich jak EVAL/01.
- Minimalizuj czas i zużycie tokenów przy zachowaniu kryteriów jakości. Ogranicz powtórne odczyty, rozmiar logów i raportów. Wykonawcy zwracają wynik, dowód i otwarte ryzyka.
- Prowadzący sprawdza pracę każdego agenta, weryfikuje zmiany i wyniki testów, zleca lub wykonuje poprawki, integruje całość i sprawdza kryteria celu przed zamknięciem.
