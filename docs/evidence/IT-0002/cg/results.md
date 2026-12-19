# CG01 — możliwości ekstrakcji CodeGraph 1.6.7

[Wejścia i kod próby](probe.cjs) · [Dane z dwóch identycznych uruchomień](observations.jsonl) · [Pochodzenie](../../IT-0001/cg/provenance.md)

Uruchomienie z katalogu AL, w PowerShell na Windows x64. Ścieżkę należy dostosować do lokalnej paczki. Skrypt diagnostyczny wywołuje wewnętrzny interfejs przypiętej wersji w pamięci, bez inicjalizacji projektu lub zapisu indeksu.

~~~powershell
$bundle = "$env:APPDATA/npm/node_modules/@colbymchenry/codegraph/node_modules/@colbymchenry/codegraph-win32-x64"
rtk proxy "$bundle/node.exe" docs/evidence/IT-0002/cg/probe.cjs "$bundle"
~~~

| Język | Potwierdzone L2 | Ograniczenia przy ekstrakcji |
|---|---|---|
| C# | Metoda Run i dwa przeciążenia Double | Jedna nierozwiązana nazwa Double. Wybór przeciążenia wymaga kolejnej analizy. |
| Rust | Funkcje run i double | Zapisano wywołanie double jako nierozwiązaną referencję. |
| Python | Funkcje run i double | Zarejestrowano rounded i double. Powiązanie aliasu z math.floor pozostaje do sprawdzenia. |
| TypeScript | Funkcje run i double | Zarejestrowano rounded i double. Plik dostawcy importu celowo nie występuje w próbie. |

Wszystkie próbki zostały sparsowane. Żadna nie wytworzyła na tym etapie gotowej krawędzi calls. To ograniczenie etapu ekstrakcji. Pełny resolver i L3–L5 wymagają osobnych prób. L0 zapewniono w postaci znanych bajtów i ścieżek, L1 (manifesty i systemy budowania) pozostaje poza przykładem. Wersja produkcyjna ma korzystać z kontraktu adaptera. Wewnętrzny moduł lib/dist/extraction jest zależny od wydania.

**Wniosek dla SG.** Dwa znalezione przeciążenia i jedna nierozwiązana nazwa w C# wystarczają do testu negatywnego. Adapter powinien zwrócić stan niejednoznaczny do czasu uzyskania silniejszego dowodu. W SG07 porównać docelowy symbol z wynikiem Roslyn.
