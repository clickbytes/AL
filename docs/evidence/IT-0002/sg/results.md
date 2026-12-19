# IT-0002 · SG/01 — import START.MD

**PASS po poprawce, 2026-12-18.** [Importer](../../../../tools/SoftwareGraph/StartImporter.cs) odczytał 12 bramek i 67 punktów §13 oraz 27 kryteriów §14.2. Wszystkie 39 rekordów ma puste `evidence`. Stan wykonania prób AL pozostaje nieustalony.

## Odtworzenie

Windows, .NET SDK 10.0.403, Python 3.14.7. Kompilacja Release zakończyła się z kodem 0 bez ostrzeżeń. [Testy](../../../../tools/SoftwareGraph/verify.py) uruchamiają CLI w katalogu tymczasowym na kopiach źródła. Polecenia z katalogu AL. Ostatnie powinno zwrócić 1.

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-SG01-check"
$cli = "$env:TEMP/AL-SG01-check/bin/SoftwareGraph/release/SoftwareGraph.dll"
rtk proxy python tools/SoftwareGraph/verify.py $cli
rtk proxy dotnet $cli import START.MD
rtk proxy dotnet $cli validate START.MD docs/evidence/IT-0001/sg/reference.json
rtk proxy dotnet $cli validate START.MD docs/evidence/IT-0001/sg/invalid.json
~~~

## Wyniki

Pierwsze 5 testów przeszło, ale recenzent znalazł błąd poza ich zakresem. Przykład `| GOV-01 | invented | test |` w bloku kodu przed rzeczywistym wierszem powodował fałszywy duplikat. Po dodaniu [filtra bloków](../../../../tools/SoftwareGraph/Markdown.cs) i dwóch testów wynik wyniósł 7/7. Skrót eksportu przypiętego dokumentu pozostał bez zmian.

| Próba | Obserwacja |
|---|---|
| Dwa importy | Identyczne bajty stdout, 39 unikalnych ID i 106 zakresów z poprawnym tekstem i SHA-256. Po zakończeniu obu procesów porównano całe obiekty `source` ze wzorcem. Zgodne 6/6 punktów R00, exit i 7/7 wspólnych kryteriów. |
| Dodatkowy wiersz UTF-8 | Po dodaniu `Łódź` z CRLF zmienił się snapshot. Po odjęciu długości prefiksu od granic wszystkich zakresów rekordy identyczne. |
| Zmiana treści SESS-01 | Zmienił się snapshot i tylko rekord SESS-01. Wszystkie ID zachowane. |
| Błędne kopie Markdown | Osobno powtórzono SESS-01 i R00, usunięto oznaczenie R03 i oznaczenie exit R00. Każda próba dała kod 1, ID w diagnostyce i pusty stdout. |
| Adnotacje SG00 | Wzorzec przyjęty. Uszkodzona kopia dała `Missing target: AL/test/R00-denied verifies AL/criterion/GOV-99`. Dodatkowy LF w dokumencie wywołał `Snapshot mismatch`. |
| Bloki kodu | Fałszywe nagłówki i GOV-01 pominięte dla obu znaczników (tyldy i odwrotne apostrofy). |
| Usunięcie GOV-01 | Nowy snapshot, 26 kryteriów, brak GOV-01. Oczekiwanie 27 kryteriów dotyczy przypiętej wersji. |

SHA-256 źródła `6601389b9a0fac6db0d5fa9d48fdf13060e914d166232265425c3bf7876194a7`. SHA-256 stdout w obu uruchomieniach na Windows przed przekodowaniem przez powłokę `f20c9760354b9399fc8ff9d28fad30feaf3fe2b9271caf8548cd76e0ab3a32b2`.

## Granice i decyzja

- [SourceDocument](../../../../tools/SoftwareGraph/SourceDocument.cs) zachowuje bajty UTF-8, końcowe spacje i zakresy bez separatorów wierszy. SG01/1 dotyczy jednego dokumentu w układzie START.MD 1.4, z jednowierszowymi punktami i wierszami tabel. Filtr pomija bloki kodu z wcięciem do trzech spacji, od trzech znaków ogrodzenia, do zamknięcia tym samym znakiem o co najmniej tej samej długości lub końca pliku.
- Etap ma ID `AL/gate/Rxx`, `source` bramki i listę źródeł `items`. Kryterium ma ID `AL/criterion/<kod>` oraz źródło w tabeli. Import nie czyta SG00. Zadania, przypięcie z §2.2, scenariusze i zależności pozostają adnotacjami. Zmiana numeracji punktów wymaga przeglądu ręcznego mapowania. Powtarzalność dotyczy eksportu pełnego dokumentu, bez trwałej bazy.
- [ReferenceCheck](../../../../tools/SoftwareGraph/ReferenceCheck.cs) sprawdza osobno snapshot, wiersze, unikalność ID, puste dowody i cele wymaganych relacji SG00. Import nie zależy od tego walidatora ani od CodeGraph.
- W IT-0003 użyć tej samej pary SG00 do sprawdzenia grafu zależności SG02. W SG03 porównać bajty odczytane z Git i z katalogu roboczego.
