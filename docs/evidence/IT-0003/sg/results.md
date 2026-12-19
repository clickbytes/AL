# IT-0003 · SG02 i SG03

**PASS w próbie autora, 2026-12-18.** Windows, .NET SDK 10.0.403. Build Release bez ostrzeżeń. [Testy](../../../../tools/SoftwareGraph/verify.py) dały 13/13, w tym 7 regresji SG01, 3 próby planowania i 3 próby źródeł. [Plan](../plan.md) i [wejściowy wzorzec SG00](../../IT-0001/sg/schema.md).

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-SG01-check"
$cli = "$env:TEMP/AL-SG01-check/bin/SoftwareGraph/release/SoftwareGraph.dll"
rtk proxy python tools/SoftwareGraph/verify.py $cli
rtk proxy dotnet $cli plan START.MD docs/evidence/IT-0001/sg/reference.json
rtk proxy dotnet $cli plan START.MD docs/evidence/IT-0001/sg/reference.json --done AL/task/R00-baseline
~~~

## SG02

**Poprawka po recenzji.** Pierwsza wersja akceptowała zmianę `source.item` na 98 i `section` na 13/R22 przy niezmienionym wierszu, co pozwalało zmienić kolejność prac. Od tej próby zadania, bramki i kryteria wymagają zgodnego punktu, sekcji i nagłówka według importera. ID bramki i kryterium sprawdzamy również względem wiersza. Walidacja działa na dostarczonym podzbiorze adnotacji. Po dodaniu regresji 14/14 testów przeszło, w tym odrzucenie każdego ze zmienionych pól i niezgodnego ID GOV-04.

[Planowanie](../../../../tools/SoftwareGraph/Planner.cs) przyjmuje zwalidowane zależności i jawne deklaracje `--done` w obrębie jednego wywołania. `next` oznacza propozycję według niezaspokojonych zależności, potem numeru punktu i ID. Nie nadaje statusów READY, VERIFIED ani PASS. Puste `criteria` w pkt 1 i 6 oznacza brak osobnych kodów akceptacji. Obowiązuje treść punktu R00.

| Wejście | Obserwacja |
|---|---|
| SG00 z PINNED, bez deklaracji | Jedyny kandydat R00-baseline. Pięć zadań ma blokady. |
| Syntetyczne ukończenie baseline | Odblokowane AOT i ConPTY. Najpierw AOT, po jego zadeklarowaniu ConPTY. Odwrócenie kolejności rekordów zachowuje wynik. |
| Odpięcie ModuleApps lub deklaracja wszystkich zadań | W obu sytuacjach brak następnego zadania. Rozróżnienie przez `blockedBy` i `declaredDone`. |
| Błędne kopie wzorca | Kod 1 i pusty stdout dla GOV-99, nieznanego zadania, niespójnego ukończenia oraz cyklu baseline → aot → baseline. Diagnostyka wskazuje uczestników. |

## SG03

[Adapter Git](../../../../tools/SoftwareGraph/GitBlob.cs) uruchamia bezpośrednio `git cat-file blob` z pełnym ID obiektu. Polecenie `import-git REPO OID START.MD` przyjmuje nazwę pliku od wywołującego. Test używa wyłącznie repozytorium tymczasowego z jednym blobem zapisanym przez `git hash-object -w --no-filters`, bez commitów.

- Blob `06e1ab5809b5ffd57b2fe2592c96c4b74b0bce3a` i plik poza Git dały identyczne bajty eksportu oraz SHA-256 źródła `6601389b9a0fac6db0d5fa9d48fdf13060e914d166232265425c3bf7876194a7`. Zamiana CRLF na LF w kopii zmieniła snapshot tej kopii. Blob nadal odtwarzał oryginał.
- Po zmianie nazwy na `Nowa nazwa.md` różniło się wyłącznie pole `path`. Brak Git, nieistniejący blob i `HEAD` zamiast pełnego ID powodowały błąd bez eksportu.
- Próba dotyczy jednego pliku i odczytu obiektu. Nie potwierdza historii ścieżki w commitach ani trwałego katalogu wielu plików. Po zmianie nazwy ręczny SG00 nadal wskazuje oryginalną nazwę i wymaga aktualizacji źródła.

Następny krok SG05 to związanie obserwacji z rewizją wejść. Stan planowania pozostaje oddzielony od wyniku próby.
