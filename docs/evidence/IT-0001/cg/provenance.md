# CG00 — pochodzenie CodeGraph i działanie query

Stan 2026-12-18, Windows x64. Wykonano analizę źródeł i porównanie pakietów. Projekt AL pozostaje bez indeksu.

## Identyfikacja

Polecenia `rtk proxy where.exe codegraph`, `rtk proxy codegraph --version` i `rtk proxy codegraph query --help` potwierdziły launcher w %APPDATA%/npm, wersję 1.6.7 oraz flagi --path, --limit (domyślnie 10), --kind i --json. Launcher npm odwołuje się do npm-shim.js. Wersja źródłowa z metadanych gitHead obu paczek to [1dd70eb2](https://github.com/colbymchenry/codegraph/tree/1dd70eb2f9987e2110f8962557f467f6107a94ae). Komentarz archiwum ZIP GitHub zawiera ten sam pełny identyfikator.

| Metadane npm | Pliki porównane bajt po bajcie | Rozbieżności |
|---|---:|---:|
| [@colbymchenry/codegraph 1.6.7](https://registry.npmjs.org/@colbymchenry/codegraph/1.6.7) | 354 | 0 |
| [@colbymchenry/codegraph-win32-x64 1.6.7](https://registry.npmjs.org/@colbymchenry/codegraph-win32-x64/1.6.7) | 1678 | 0 |

Odtworzenie kontroli polega na odczytaniu dist.tarball i dist.integrity dla każdej paczki, wyliczeniu SHA-512 skompresowanego archiwum, a następnie porównaniu każdego zwykłego pliku z pominięciem przedrostka package/ z jego kopią w node_modules. Oba skróty zgodziły się z rejestrem. Dodatkowe pliki poza manifestem archiwum i powtarzalność kompilacji ze źródeł pozostają poza tym pomiarem.

~~~text
codegraph           sha512-A3k8VPDF8T5bpVHuLVzpWvBgl3Hh4avvWlFYo6jY7CAEZ7Qcx1fFVvN/aFkPAEIRpFlkr7fs0v3R6yHRx0bNgw==
codegraph-win32-x64 sha512-3sJog6gH6Dn/aQgK6Fus7pbH0r8+jGCzIIjpiRDyTWZFs4CJ0MX/zD9LS3fmzA2rTyc4UfropvSHCIV20dPHWw==
~~~

[LICENSE w przypiętej rewizji](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/LICENSE) zawiera MIT i Copyright (c) 2026 Colby Mchenry. Przy redystrybucji zachować treść informacji licencyjnej i praw autorskich. Osobnej kontroli przed dystrybucją wymagają biblioteki i dołączony runtime. W pilocie używamy zewnętrznej instalacji.

## Ścieżka statyczna dla query --json

1. npm-shim.js, resolveInstalledBundle, wiersze 77–87. Na Windows przygotowuje node.exe i lib/dist/bin/codegraph.js z paczki platformowej. W zainstalowanym JS rejestracja polecenia występuje w wierszu 1073.
2. [src/bin/codegraph.ts, 1579–1604](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/bin/codegraph.ts#L1579). Commander rozwiązuje ścieżkę projektu i sprawdza jego inicjalizację. [src/directory.ts, 145](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/directory.ts#L145) wymaga bazy codegraph.db. Brak inicjalizacji kończy ścieżkę z kodem 1.
3. [openIndexToRead, 401–409](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/bin/codegraph.ts#L401) otwiera CodeGraph z readOnly i ostrzega na stderr podczas trwającej przebudowy indeksu.
4. [CodeGraph.searchNodes, 2767](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/index.ts#L2767) deleguje do [QueryBuilder.searchNodes, 1993](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/db/queries.ts#L1993). Parser wydziela ograniczenia pól. Wyszukiwanie tekstowe ma kolejne ścieżki dopasowania, w tym LIKE. Wynik wymaga sprawdzenia tożsamości symbolu.
5. [CLI, 1606–1621](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/bin/codegraph.ts#L1606) pobiera o jeden wiersz więcej, obniża pozycję plików generowanych i wypisuje tablicę JSON na stdout. Informacja o obcięciu trafia wyłącznie na stderr.

## Konsekwencje i kolejne próby

- CG01. Oddzielić obecność parsera od rzeczywistego rozwiązywania referencji w każdym języku. Przygotować przykłady z przeciążeniem, importem przez alias i implementacją interfejsu.
- CG02. Porównać ID po edycji, przeniesieniu i pełnej przebudowie na dopuszczonym indeksie. Referencję wiązać z wersją wejść.
- CG03. Odczytywać stdout, stderr i kod wyjścia oddzielnie. Przetestować pełny, pusty, ucięty, częściowy i błędny wynik. Zachować ostrzeżenia również przy kodzie 0. 
- CG07. Decyzję o forku oprzeć na odtworzonych lukach i kosztach utrzymania.
