# IT-0008 · SoftwareGraph — próba odtworzenia

**2026-12-18, PASS w zakresie lokalnego zestawu.** Na tym samym komputerze wykonano czystą kompilację i publikację do nowych katalogów tymczasowych. Pierwszy przebieg dał 29/29 oraz osobną próbę z rzeczywistym CLI CodeGraph. Po rozszerzeniu SG04 powtórzono cały zestaw z wynikiem 37/37 i NO_INDEX. Starsza biblioteka AL.PtyProbe.dll nie jest już potrzebna do podstawowej kontroli.

## Jedna procedura

Na Windows x64 otworzyć PowerShell 7 z katalogu AL. Wymagane są oryginalne bajty START.MD 1.4 i zapisanych danych testowych, .NET SDK 10 wraz z runtime x64, Python 3.10+, Git, PowerShell 7 x64 jako `pwsh.exe` na PATH, RTK i [CodeGraph 1.6.7](../../IT-0001/cg/provenance.md) z paczką win32-x64. Użyto SDK 10.0.403, Python 3.14.7 i PowerShell 7.6.6.

~~~powershell
rtk proxy python tools/SoftwareGraph/verify_all.py
~~~

[Skrypt](../../../../tools/SoftwareGraph/verify_all.py) domyślnie szuka paczki platformowej w globalnej instalacji npm pod APPDATA. Przy innym układzie dodać `--bundle` z zaufaną ścieżką katalogu zawierającego `node.exe` i `lib/dist/bin/codegraph.js`. Opcja `--save` przyjmuje nowy katalog na raporty. W wykonanej próbie użyto `--save docs/evidence/IT-0008/sg/observed`. Nie używać powtórnie tego samego katalogu. Zestaw przerywa się po błędzie.

| Kontrola | Wynik |
|---|---|
| Import, planowanie, snapshot Git i pliku, pakiet źródłowy | 16/16 |
| Ocena utrwalonych raportów IT-0004 | 3/3 |
| Procesy symulujące CLI, w tym odpowiedzi niepełne, limit i timeout | 4/4 |
| Aktualność nowej historii, zmiany wejść, braki i sama sugestia | 6/6 |
| Wznowienie z manifestu na oddzielnych danych kontrolnych | 8/8 w drugim przebiegu |
| Rzeczywisty [status w pustym katalogu](observed/no-index.json) | NO_INDEX, brak sugestii i brak nowych plików |

## Nowe obserwacje

[Test aktualności](../../../../tools/SoftwareGraph/verify_freshness.py) opublikował bieżący AL.PtyProbe w Release, uruchomił go dwukrotnie z `--containment` i przekazał oba raporty do bieżącego adaptera z START.MD. [Osobna historia](observed/runs.json) zawiera skróty raportów i biblioteki odczytanej z nowej publikacji. Kontrole zmian wykonano na kopiach. Testy nie wymagają odtworzenia tego samego skrótu przy kolejnej publikacji.

| Raport | Odmowa | Kontrola dodatnia |
|---|---|---|
| [01](observed/al/containment-01.json) | PASS, 15 ms | PASS, 201 ms |
| [02](observed/al/containment-02.json) | PASS, 14 ms | PASS, 199 ms |

Poza podstawowym zestawem ponownie sprawdzono 6/6 testów w [trybie historycznym](../../IT-0007/sg/results.md), podając oryginalną bibliotekę jako drugi argument `verify_freshness.py`. SHA-256 historii IT-0004 pozostał równy `174450a862a526263e388809b964fe42d5dd144ab47008a0a2f0232e3cdcf0b6`.

Nie wykonano próby na oddzielnym komputerze. Ponownie wykorzystano zainstalowane narzędzia i lokalne zależności SDK. Dodatnia odpowiedź CodeGraph pochodzi wyłącznie z [kontrolowanej symulacji](../../IT-0006/sg/results.md). Nie tworzono indeksu. Zaliczenie zestawu nie zamyka SG06 ani GOV-02.

## SG04 — odczyt przekazania

Komenda `resume ROOT MANIFEST` przyjmuje manifest pod katalogiem ROOT. Położenie argumentu MANIFEST można podać bezwzględnie albo względem katalogu procesu. W JSON stosujemy ścieżki względne do ROOT z ukośnikiem. [Walidator](../../../../tools/SoftwareGraph/Resume.cs) sprawdza składnię wersji 1, ID iteracji i zadania, unikalność ścieżek, obecność START.MD i notatki oraz SHA-256 bajtów każdego wejścia. Limit manifestu to 1 MiB, notatki UTF-8 256 KiB. [Adapter AL](../../../../tools/SoftwareGraph/Adapters/ProbeSources.cs) dodatkowo sprawdza nowe pliki .cs oraz .csproj bezpośrednio w spikes/AL.PtyProbe.

[Przykład syntetyczny](resume-fixture.json) obejmuje zgodny komplet (CURRENT, kod 0), dodanie Extra.cs (STALE, kod 3) i następnie usunięcie test.json (MISSING, kod 3). Tylko pierwsza odpowiedź ujawnia treść brief. Status informuje o zgodności plików z manifestem, bez oceny kryteriów produktu. Nie używano tu właściwych danych przekazania.

[Testy](../../../../tools/SoftwareGraph/verify_resume.py) sprawdzają także uszkodzony manifest, wyjście poza katalog, puste lub powtórzone ścieżki, limity, link twardy i junction. Dwa początkowe błędy testu poprawiono, wskazując pełny cel junction i przekazując zewnętrzny manifest do procesu. Wadliwe dane dają kod 1 i pusty stdout. [Kontrola ścieżek](../../../../tools/SoftwareGraph/WorkspaceFiles.cs) zakłada lokalne, stabilne drzewo plików. Nie zapewnia atomowego snapshotu przy równoczesnej podmianie katalogów. Kontrola liczby linków twardych dotyczy Windows. Manifest nie ma podpisu.
