# IT-0007 · SG05 — aktualność zapisanej próby

**PASS dla zakresu [planu](../plan.md), 2026-12-18.** Ten sam [raport AL](../../IT-0004/al/containment-01.json) jest [aktualny dla kodu z IT-0004](same-code.json), ale [nieaktualny dla biblioteki z IT-0005](later-code.json). Obie biblioteki odczytano z opublikowanych plików w TEMP, bez ładowania kodu. SHA-256 późniejszej biblioteki zgadza się z [osobną regresją IT-0005](../../IT-0005/al/containment-regression.json). Późniejszy przebieg nie zastępuje wcześniejszego.

[Historia](../../IT-0004/sg/runs.json) ma SHA-256 `174450a862a526263e388809b964fe42d5dd144ab47008a0a2f0232e3cdcf0b6`. Narzędzie czyta ją bez zapisu. [Dodatkowe porównanie drzewa](tree.json) z [manifestem IT-0004](../../IT-0004/al/sources.sha256) wskazało zmiany 5 z 14 oryginalnych plików. Jest to obserwacja z katalogu roboczego w chwili próby. Nie obejmuje dodanych później plików i nie dowodzi zgodności źródeł z binariami.

## Reguły i obserwacje

[Porównanie](../../../../tools/SoftwareGraph/Freshness.cs) rozróżnia wersję wiersza kryterium, surowe bajty raportu i kod biblioteki. [Adapter AL](../../../../tools/SoftwareGraph/Adapters/ContainmentHistory.cs) dobiera historię po ID kryterium i nazwie raportu, ponownie sprawdza obserwacje i porównuje je z zapisanymi wynikami. Nie uruchamia testu. CURRENT dotyczy wyłącznie zgodności tej pary prób z danymi wejściowymi. Nie nadaje VERIFIED i nie zamyka GOV-02.

| Wejście | Stan |
|---|---|
| Obie zarejestrowane próby z oryginalnymi wejściami | CURRENT |
| Przesunięcie wiersza GOV-02 bez zmiany jego bajtów | CURRENT, zapisane różne SHA-256 dokumentu |
| Edycja lub zniknięcie GOV-02 | STALE dla kryterium |
| Dodatkowy LF w raporcie albo zastąpienie go sugestią z CG05 | STALE dla raportu |
| Zmieniony bajt kodu albo użycie nowszej biblioteki | STALE dla kodu |
| Brak raportu albo biblioteki | MISSING |
| Brak historii, pusta lista prób lub sama sugestia w miejscu historii | NO_HISTORY |
| Rozbieżność utrwalonej i odtworzonej oceny | UNCONFIRMED |

## Powtórzenie

Build Release bez ostrzeżeń. [Testy zmian na kopiach](../../../../tools/SoftwareGraph/verify_freshness.py) 6/6. Regresje importu, planowania i kontekstu 16/16, rejestracji 3/3 oraz adaptera CLI 4/4. Z katalogu AL na Windows z .NET SDK 10.0.403 i Pythonem uruchomić poniższe polecenia. Ostatnie powinno wykazać nieaktualny kod.

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-SG06-check"
$cli = "$env:TEMP/AL-SG06-check/bin/SoftwareGraph/release/SoftwareGraph.dll"
$old = "$env:TEMP/AL-Pty-w4/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.dll"
$new = "$env:TEMP/AL-Pty-w5/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.dll"
$history = "docs/evidence/IT-0004/sg/runs.json"
$report = "docs/evidence/IT-0004/al/containment-01.json"
rtk proxy python tools/SoftwareGraph/verify_freshness.py $cli $old
rtk proxy dotnet $cli freshness START.MD $history $report $old
rtk proxy dotnet $cli freshness START.MD $history $report $new
~~~

CLI zwraca 0 dla CURRENT, 3 dla pozostałych poprawnie odczytanych stanów i 1 dla błędów danych. Do kontroli pozytywnej potrzebne są oryginalne bajty biblioteki. Po usunięciu plików TEMP same skróty ich nie odtworzą. Przyjmujemy zaufaną historię lokalną. Nie ma podpisu, kontroli całego środowiska ani automatycznego wykrywania innych wymagań wpływających na GOV-02. Kolejna próba po zmianie kodu powinna mieć własny raport.
