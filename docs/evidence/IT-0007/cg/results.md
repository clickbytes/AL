# CG06 · wiązania wywołań C#

2026-12-18 · **PARTIAL**. Roslyn i diagnostyczna ekstrakcja CodeGraph 1.6.7 zostały uruchomione. Obie własne reguły oparte na nazwach utworzyły błędną parę dla zewnętrznego wywołania. **Pełny resolver i adapter indeksu oraz wariant C pozostają NOT RUN.** Katalog AL nie ma indeksu. Nie tworzono go.

Do SG07 przekazywać nazwę z ekstrakcji jako obserwację składniową, a dopasowanie po nazwie jako hipotezę. Przed przypisaniem konkretnej metody do krawędzi C# sprawdzić symbol w kompilacji danego projektu i konfiguracji. Jeśli takiej kompilacji nie ma, zachować nierozwiązane odwołanie.

## Wzorzec i korekta

[Metodę](method.md), [ręczny wzorzec](gold.json), [przykład](Fixture.cs) i [DataSource z AL.IpcProbe](../../../../spikes/AL.IpcProbe/DataSource.cs) przypięto [skrótami](frozen.json) o [13:13:12 UTC](frozen.utc). Wzorzec nie był wejściem dla Roslyn, ekstraktora ani heurystyk. Ich osobne procesy dostały ścieżki źródeł lub zapis ekstrakcji. Skrypt sterujący weryfikował skróty. Punktacja powstała po zebraniu wyników.

Pierwsze [uruchomienie](attempt-01/roslyn-error.log) nie dotarło do analizy. Przekazanie DLL z katalogu runtime do Roslyn objęło bibliotekę natywną i wywołało CS0009. [Powtórzenie](publish-02.log) użyło katalogu referencji Microsoft.NETCore.App.Ref 10.0.14 dla net10.0. Zastosowano jedną kompilację C# 14 obu plików z włączonym nullable. Wybrany fragment AL korzysta z globalnych using z Fixture. Nie odtworzono całej konfiguracji MSBuild projektu IPC.

**Błąd wzorca.** W metodzie zapisano Second → Other.Read. Ręcznie wpisałem w JSON cel 16, czyli wiersz otwierający klasę. Deklaracja metody jest w wierszu 17. Błąd ujawnił się przy porównaniu. Prowadzący niezależnie odczytał wszystkie osiem par w tych samych źródłach po otrzymaniu informacji o rozbieżności. [Korekta](gold-erratum.json) zmienia tylko lokalizację celu pary z wiersza 27. Zachowano obie oceny tych samych wyników. Druga ocena powstała po obejrzeniu wyników, bez ponownego wyboru przypadków.

## Zbiory par

TP oznacza wspólne pary, FP dodatkowe pary, FN brakujące. Powtórzone wywołania tego samego celu przez tę samą metodę liczą się raz. [Pierwotna ocena](attempt-02/report.json) i [ocena po korekcie](attempt-02/report-erratum.json) zawierają listy wszystkich różnic. Wyniki dla plików, precyzja i czułość dotyczą korekty.

| Źródło par | Pierwotne TP/FP/FN | Po korekcie TP/FP/FN | Fixture | DataSource | Precyzja | Czułość |
|---|---|---|---|---|---:|---:|
| [Roslyn 5.9](attempt-02/roslyn.json) | 7/1/1 | 8/0/0 | 5/0/0 | 3/0/0 | 100% | 100% |
| [Gotowe krawędzie calls w ekstrakcji](attempt-02/extract.json) | 0/0/8 | 0/0/8 | 0/0/5 | 0/0/3 | nieokreślona | 0% |
| [A · wszystkie nazwy](attempt-02/all.json) | 7/6/1 | 8/5/0 | 5/5/0 | 3/0/0 | 61,5% | 100% |
| [B · tylko jednoznaczne](attempt-02/unique.json) | 4/1/4 | 4/1/4 | 1/1/4 | 3/0/0 | 80% | 50% |

Ekstraktor zwrócił 17 deklaracji metod, 27 nierozwiązanych nazw calls i zero gotowych krawędzi calls. Dwie nazwy pochodzą spoza ciał metod, z inicjalizatora pola i właściwości. W [dodatkowej kontroli po pomiarze](attempt-02/audit.json) wszystkie 25 wystąpień w zakresie zgadzało się z Roslyn według metody wywołującej, wiersza, prostej nazwy i liczności. To sprawdzenie nazw nie wybiera przeciążenia ani typu docelowego.

Obie [heurystyki](../../../../spikes/AL.BindingProbe/infer.cjs) używają ostatniej części nazwy po kropce. Odrzucają m.in. dostępną kwalifikację Operations i Other. A dodaje dwa niewłaściwe przeciążenia i dwie pomylone metody Read. B pomija cztery poprawne pary z niejednoznacznymi nazwami. Obie wybierają Other.Abs dla Math.Abs, choć wywołanie należy do biblioteki systemowej. Wyniki A i B dotyczą wyłącznie tych reguł. Trzy proste pary z DataSource nie wystarczają do oceny jakości na większym projekcie.

## Koszt

[Trzy serie](attempt-02/costs.jsonl), każda w tej samej kolejności, z nowym procesem na etap. Wyniki stdout danego etapu były identyczne bajtowo we wszystkich powtórzeniach. Poniżej mediany. Czas ścienny obejmuje RTK i zebranie wyjścia. CPU i szczyt pamięci to odczyty samego procesu przed wyjściem, odpowiednio TotalProcessorTime i PeakWorkingSet64 w .NET oraz resourceUsage w Node. Czas CPU może przekraczać czas ścienny.

| Proces | Czas ms | CPU ms | Szczyt MiB | stdout B | Same pary JSON B |
|---|---:|---:|---:|---:|---:|
| Roslyn | 502,89 | 562,5 | 79,56 | 3524 | 290 |
| Ekstrakcja | 230,08 | 202 | 91,38 | 6089 | 2 |
| A po ekstrakcji | 66,41 | 31 | 51,35 | 484 | 460 |
| B po ekstrakcji | 61,62 | 30 | 51,36 | 215 | 188 |

Mediana samej reguły po odczycie JSON to 0,233 ms dla A i 0,120 ms dla B. Trzeba do nich doliczyć ekstrakcję i koszty procesu. Rozmiar stdout obejmuje różne szczegóły diagnostyczne. Ostatnia kolumna porównuje zwarty zapis samych par w UTF-8. Nie mierzono tokenów, efektu na jakości odpowiedzi agenta ani kosztu pieniężnego.

## Odtworzenie

[Manifest wersji i skrótów](manifest.json) · [kod](../../../../spikes/AL.BindingProbe/) · [pochodzenie ekstraktora](../../IT-0001/cg/provenance.md). PowerShell 7 z katalogu AL. Użyto Node 24.22.1 dołączonego do paczki CodeGraph i niepublicznego modułu lib/dist/extraction. Ekstrakcja działa na każdym pliku oddzielnie i nie dostaje modelu kompilacji.

~~~powershell
$cg = 'docs/evidence/IT-0007/cg'
$probe = 'spikes/AL.BindingProbe'
$bundle = "$env:APPDATA/npm/node_modules/@colbymchenry/codegraph/node_modules/@colbymchenry/codegraph-win32-x64"
$refs = "$env:ProgramFiles\dotnet\packs\Microsoft.NETCore.App.Ref\10.0.14\ref\net10.0"
$art = "$env:TEMP\AL-Binding-$([guid]::NewGuid())"
rtk proxy dotnet publish "$probe/AL.BindingProbe.csproj" -c Release -r win-x64 --self-contained false --artifacts-path $art
$exe = "$art\publish\AL.BindingProbe\release_win-x64\AL.BindingProbe.exe"
rtk proxy python "$probe/run.py" $bundle $exe $refs "$art/results"
rtk proxy python "$probe/score.py" "$cg/gold.json" "$art/results"
rtk proxy python "$probe/score.py" "$cg/gold-erratum.json" "$art/results"
rtk proxy python "$probe/audit.py" "$cg/attempt-02"
~~~

Ostatnie polecenie sprawdza zamrożone wyniki i korektę. Do audytu nowego przebiegu skopiować oba pliki gold do katalogu nadrzędnego wyników i podać ścieżkę nowego przebiegu.
