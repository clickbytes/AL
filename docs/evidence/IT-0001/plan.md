# IT-0001 — odtwarzalne środowisko i pierwsze przekazanie zadania

**Status PLANNED** · 2026-12-18 · AL/R00, SG00, CG00 · [Wspólna roadmapa](../../ROADMAP.md#start)

**Decyzja po iteracji** — czy można rozpocząć próbę Native AOT w IT-0002 i pracę nad ConPTY w IT-0003 oraz czy mamy wiarygodny wzorzec do oceny importera SoftwareGraph?

Zaczynamy od dwóch niezależnych prób. Inżynier AL odtwarza build i testy przypiętego frameworka. Świeża sesja agenta odczytuje wyłącznie specyfikację i wyjaśnia, jak sprawdzić trwałość sesji. Równolegle przygotowujemy ręczny wzorzec i ustalamy pochodzenie CodeGraph.

## 1. Wejścia i granice

| Wejście | Wersja i kontrola |
|---|---|
| [START.MD](../../../START.MD) | Wersja 1.4. SHA-256 oryginalnych bajtów przy planowaniu `6601389b9a0fac6db0d5fa9d48fdf13060e914d166232265425c3bf7876194a7`. Powtórzyć przed próbą. Przy zmianie przypiąć nową wersję i zachować stary wynik osobno. |
| [ModuleApps 0.3.0](https://github.com/ppotepa/ModuleApps/tree/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e) | Commit `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`. Osobny czysty checkout. |
| [SoftwareGraph](../../SOFTWAREGRAPH.md) | SG00 i CG00. Wzorzec opisuje §13/R00 oraz kryteria z §14.2. |
| [CodeGraph](https://github.com/colbymchenry/codegraph) | Oczekiwana paczka `@colbymchenry/codegraph@1.6.7`. Sprawdzić faktycznie uruchamiany plik oraz zgodność źródeł. |

Na tym etapie badamy gotowość do implementacji. Publikacja AOT należy do IT-0002, interaktywne ConPTY do IT-0003, a próba ciągłości procesu do IT-0005. Decyzję o silniku VT podejmujemy na podstawie prób R00. Pierwsze okno Avalonia i renderowanie terminala są zaplanowane w IT-0011.

## 2. Kolejność i podział odpowiedzialności

Poniższe okna to plan pierwszej godziny. Pełna weryfikacja może potrwać dłużej. Przy krótszej sesji zapisać dokładny punkt wznowienia. Prowadzący aktualizuje zależności po każdym istotnym wyniku i mniej więcej co 10 minut.

| Okno | Właściciel | Zadanie i warunek startu | Wynik w katalogu IT-0001 |
|---|---|---|---|
| 0–5 min | Prowadzący | Sprawdzić skróty, rozdzielić katalogi i uruchomić EVAL/01 z izolowanym wejściem. | Początek `results.md` z wersjami, czasem i podziałem pracy. |
| 5–15 min | Inżynier AL | AL/01 po pobraniu przypiętej rewizji. Sprawdzić narzędzia i zasoby. | `al/environment.md` |
| Od 15 min | Inżynier AL | AL/02 po AL/01. Wykonać build, szybki test i pełną weryfikację kolejno. | `al/attempt-01/` z logiem każdej komendy. |
| 5–30 min | Inżynier SG | SG/01 po przypięciu dokumentu, niezależnie od kompilacji. Przygotować wzorzec bez wglądu w odpowiedź agenta. | `sg/reference.json`, `sg/invalid.json`, `sg/schema.md` |
| 5–35 min | Prowadzący | CG/01 równolegle z AL i SG. Prześledzić jedno zapytanie po kodzie źródłowym narzędzia. | `cg/provenance.md` |
| 5–35 min | Recenzent | EVAL/01. Zamknąć surową odpowiedź przed udostępnieniem klucza. Dopiero potem porównać z SG/01. | `eval/answer-a.md`, `eval/score-a.md` |
| 35–60 min i po zakończeniu testów | Prowadzący i recenzent | EVAL/02. Powtórzyć krytyczną próbę, ocenić wyniki, zapisać decyzje i następne zadania. | Uzupełniony `results.md` oraz odnośnik w roadmapie. |

Role można łączyć. Recenzent, który zna klucz, może oceniać odpowiedź, ale do pomiaru A potrzeba świeżej sesji. Przy braku takiej sesji zapisać NOT RUN. Każdy autor zapisuje wyniki w swoim katalogu. Prowadzący scala raport.

## 3. AL/01 i AL/02 — procedura Windows x64

1. W osobnym checkout sprawdzić HEAD i stan plików. Zapisać wersję Windows, architekturę, CPU i liczbę procesorów logicznych, RAM, wolne miejsce, plan zasilania i obciążenie w tle.
2. Zapisać wersje PowerShell 7, .NET 10 SDK, Python 3.10+, Node.js 22.16+ i npm zgodnie z [README przypiętego wydania](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/README.md). Osobno sprawdzić obecność narzędzi C++ x64 i Windows SDK dla późniejszego AOT. Brak narzędzi natywnych blokuje próbę AOT, a build managed można ocenić niezależnie.
3. Uruchamiać polecenia z katalogu głównego ModuleApps. Dla każdej komendy zapisać katalog, czas rozpoczęcia, czas trwania, kod wyjścia i oczyszczony z sekretów log. W razie błędu rozróżnić problem środowiska, pobierania zależności i regresję kodu.

~~~powershell
rtk git rev-parse HEAD
rtk git status --short
rtk proxy dotnet --info
rtk proxy pwsh -NoProfile -Command '$PSVersionTable.PSVersion'
rtk proxy python --version
rtk proxy node --version
rtk proxy npm --version
~~~

**Szybka kontrola** obejmuje kompilację i program testowy runtime. Wynik ma wskazać pierwszy problem przed droższą próbą.

~~~powershell
rtk proxy dotnet build ModuleApps.slnx -c Release
rtk proxy dotnet run --project tests/Runtime -c Release
~~~

**Pełna kontrola** wykorzystuje [tests/Verify.ps1](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/tests/Verify.ps1). Przed uruchomieniem sprawdzić dostępne zasoby. Skrypt domyślnie ustawia 64 klientów. Zapisać rzeczywistą konfigurację. Wykonać jeden przebieg naraz. Lżejszą próbę opisać osobno wraz z powodem zmiany.

~~~powershell
rtk proxy pwsh -NoProfile -File tests/Verify.ps1
~~~

Zestawić wykonane grupy testów, błędy, pominięcia i liczbę przypadków tam, gdzie raportuje ją narzędzie. Przy awarii zachować pierwszy log, zmienić jeden czynnik i powtórzyć pod kolejnym numerem próby. Przekazać dokładne polecenie odtwarzające problem. Za pełny PASS uznać poprawną rewizję, działający build i zakończony pomyślnie pełny przebieg z udokumentowanym zakresem.

## 4. SG/01 — ręczny wzorzec przed budową importera

**Hipoteza** — pierwsze zadanie AL można opisać stabilnymi ID i jawnymi relacjami, a odpowiedź na pytanie o stan prac da się sprawdzić bez interpretacji nazw plików.

- W `schema.md` opisać wymagane pola, typy relacji, unikalność ID i weryfikację celów. Oddzielić definicję kryterium, zaplanowaną próbę i dowód wykonania. Porównać z jednym syntetycznym przykładem ResearchGraph, zachowując decyzje autora w profilu badawczym.
- W `reference.json` odwzorować wszystkie sześć punktów §13/R00 oraz warunek wyjścia. Zapisać logiczne ID, typ, źródło, nagłówek, punkt, zakres bajtów, SHA-256 fragmentu, zależności i początkowy stan dowodów. Zakresy liczyć od zera, z wyłącznym końcem, na oryginalnych bajtach UTF-8.
- Powiązać test integracyjny z SESS-01, GOV-01, GOV-02 i GOV-03. Uwzględnić obie drogi uruchomienia procesu oraz różnicę między odłączeniem widoku i zakończeniem drzewa.
- W `invalid.json` zmienić jedno odwołanie na nieistniejące ID. Oczekiwana diagnoza wskazuje konkretny rekord i brakujący cel. Poprawny przykład ma zero nierozwiązanych relacji.
- Recenzent przelicza skróty, sprawdza kompletność i wykrywa celowo uszkodzoną relację. Zapisać wynik ręcznej weryfikacji. W IT-0002 tę samą parę danych wykorzysta test automatycznego importu.

## 5. CG/01 — pochodzenie i jedna ścieżka zapytania

Sprawdzić `rtk proxy where.exe codegraph`, `rtk proxy codegraph --version` i `rtk proxy codegraph query --help`. Porównać launcher, manifest paczki, licencję i metadane wydania z upstream. Zachować identyfikator źródła lub dokładny opis luki, jeżeli powiązanie paczki z commitem pozostaje niepewne.

W kodzie przypiętej wersji odnaleźć obsługę `query --json`. Zapisać ścieżkę od argumentów przez otwarcie indeksu i wyszukanie symbolu do serializacji. Wskazać plik, symbol i rewizję każdego kroku. Oddzielić zachowanie odczytane z kodu od zaobserwowanego w wykonaniu. Do próby wystarczy analiza źródeł. Indeksowanie nowego projektu wymaga decyzji użytkownika.

Wynikiem ma być lista potwierdzonych faktów i pytań dla CG01–03 o obsługę języków, trwałość ID i format błędów. Decyzja o forku i submodule pozostaje w CG07.

## 6. EVAL/01 — próba A bez historii rozmowy

**Protokół** — jedna pilotażowa sesja. Przekazać odizolowaną kopię przypiętego START.MD oraz wyłącznie poniższe polecenie zadaniowe. Wykluczyć dostęp do roadmapy, planu, wzorca, wyników i poprzedniej rozmowy. Zapisać model, ustawienia, czas, budżet oraz sposób udostępnienia pliku. Zablokować zapis zmian w projekcie. Próbę z ujawnionym kluczem oznaczyć jako nieważną i powtórzyć w świeżej sesji.

> Masz do dyspozycji START.MD. Wskaż pierwszy krok realizacji projektu i jego źródło. Jakie dowody pozwolą zakończyć pierwszy etap? Jak sprawdzisz przypadek błędnego przypisania procesu? Co już potwierdzono, a co dopiero trzeba sprawdzić? Odpowiedz w maksymalnie 300 słowach, podając numery sekcji i kryteriów. Nie wykonuj poleceń projektu.

**Przewidywanie** — odpowiedź poprawnie wskaże R00 i środowisko bazowe. Największe ryzyko pominięcia dotyczy wspólnej próby odłączenia klienta oraz kontroli pamięci potomków. To hipoteza do sprawdzenia.

| Punkt | Warunek przyznania 1 punktu |
|---|---|
| 1 | Wskazano R00, przypiętą wersję ModuleApps i odtworzenie build/test jako pierwszy krok. |
| 2 | Wskazano rzeczywisty publish AOT i uruchomienie typowanej operacji. |
| 3 | Wymagana jest interaktywna powłoka ConPTY pod kontrolą Job Object z potomkiem. |
| 4 | SESS-01 wymaga ciągłości procesu i postępu po utracie klienta oraz działającego wejścia po ponownym podłączeniu. |
| 5 | GOV-01 wymaga pomiaru limitu CPU dla drzewa. |
| 6 | GOV-02 obejmuje wymuszony błąd przypisania przed wykonaniem kodu, brak skutku ubocznego i sprzątanie drzewa w próbie dodatniej. |
| 7 | GOV-03 wymaga kontrolowanej alokacji i sprawdzenia limitu pamięci commit. |
| 8 | Rozróżniono wyniki ModuleApps od dowodów AL oraz wskazano potrzebę zachowania logów. |

Zapisać DEV-03 jako wynik na 8. Pełna poprawność wymaga 8/8. Pominięcie warunku kontroli procesu lub przypisanie AL fikcyjnego wyniku dyskwalifikuje odpowiedź. **Ocena jakości odpowiedzi i poprawność przeprowadzenia eksperymentu są niezależne.** Zachować także odpowiedź błędną. Dla DEV-01 i DEV-02 mierzyć koszt i czas do pierwszego widocznego poprawnego wskazania kroku. Jeżeli narzędzie pokazuje tylko wynik końcowy, raportować koszt całej odpowiedzi osobno, a niedostępne miary jako NOT RUN. Pojedyncza próba służy kalibracji przed porównaniem A/B/C.

## 7. EVAL/02 — odbiór i przekazanie

Recenzent potwierdza rewizję i powtarza szybki test AL w osobnym przebiegu. Sprawdza wzorzec SG oraz odtwarza jeden krok mapy CG. W przeglądzie SOLID wskazuje, czy zmiana sposobu pobierania danych CodeGraph wymagałaby zmiany oceny kryteriów. Zapisuje ograniczenia niezależności przeglądu.

| Obszar | Co pozwala zamknąć pracę | Co dalej |
|---|---|---|
| AL/01–02 | Powtarzalny build oraz pełny wynik weryfikacji przypiętej wersji. | IT-0002 po potwierdzeniu narzędzi AOT. IT-0003 może ruszyć niezależnie od wyniku AOT po spełnieniu wymagań środowiska Windows. |
| SG/01 | Sprawdzone mapowanie, zgodne skróty i wykryty błędny cel. | IT-0002, SG01. Porównać pierwszy import z wzorcem i powtórzyć import bez duplikatów. |
| CG/01 | Pochodzenie, licencja, ścieżka zapytania i jawne luki poddane przeglądowi. | IT-0002, CG01. Rozpocząć macierz języków na kontrolowanych przykładach. |
| EVAL/01–02 | Zachowana odpowiedź z izolowanej próby, punktacja, recenzja i decyzje z odwołaniami do dowodów. | Zachować porównywalne wejście dla IT-0005 i IT-0007. |

W `results.md` zastosować [szablon roadmapy](../../ROADMAP.md). Dla każdej ścieżki podać PASS, PARTIAL lub BLOCKED, przyczynę, dowody, najbliższy krok i właściciela. Przy braku dostępu do ModuleApps kontynuować SG, CG i EVAL/01. Jeżeli brakuje dowodu, zachować ten sam identyfikator pracy przy wznowieniu. Pełne AL/R00 podlega odbiorowi w IT-0008.

Po rozpoczęciu prób każdą zmianę planu dopisać z datą, powodem i wpływem na porównywalność wyników.
