# IT-0010B · Zakres zapisu w rezerwacjach

Zadanie S3 dodaje opcjonalne `--writes PATH ...`. Sprawdzenie zakresu innych zadań i zapis nowej rezerwacji odbywają się pod dotychczasową blokadą magazynu. Aktywny wspólny plik powoduje `WRITE_CONFLICT` i kod 3. Zakończenie albo wygaśnięcie zwalnia zakres, a przejęcie zadania nadal zwiększa wersję.

| Sprawdzenie | Wynik |
|---|---|
| Osiem procesów i osiem różnych zadań z jednym wspólnym plikiem | Jedna aktywna rezerwacja, siedem odmów, jeden zapisany rekord. Wielkość liter ścieżek różniła się między klientami. |
| Dwa rozłączne zakresy po kolizji | Obie rezerwacje przyjęte, treść istniejącego pliku zachowana, brak utworzenia pliku planowanego. |
| Wygaśnięcie, zakończenie i powrót tego samego właściciela | Zakres wrócił do użycia, wynik starej wersji odrzucony. |
| Walidacja plików i stanu | Ścieżki poza zakresem, dowiązania, katalog zamiast pliku, powielenie ścieżki oraz rekord pod niewłaściwą nazwą spowodowały błędy bez zmiany rekordów. |
| Zgodność wcześniejszego CLI | 6/6 testów poprzedniego zestawu rezerwacji. Wywołanie bez zakresu nadal zwraca rekord bez pola `writeFiles`. |

Nowy zestaw przeszedł 4/4 testy. Walidacja na Windows x64 z SDK .NET 10.0.403. Budowa Release zakończyła się z kodem 0 bez ostrzeżeń. SHA-256 badanego SoftwareGraph.dll to `54B095ABF38A468DBDCCDA64E9A609E7AD9BE1E409389C28C2EAD8D5466B12B2`.

```powershell
$output = Join-Path $env:TEMP 'AL-sg-conflicts-001'
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path $output
$dll = Join-Path $output 'bin/SoftwareGraph/release/SoftwareGraph.dll'
rtk proxy python -B tools/SoftwareGraph/verify_conflicts.py $dll -v
rtk proxy python -B tools/SoftwareGraph/verify_reservations.py $dll -v
```

Decyzję o zakresie podejmują współpracujące procesy w jednym magazynie. Kontrola uwzględnia wyłącznie zadeklarowane pliki przy stabilnej strukturze katalogów. Planowane pliki wymagają istniejącego katalogu nadrzędnego. Integracja z pełnym zestawem oraz niezależny przegląd należą do prowadzącego.

[Instrukcja CLI](../../../../tools/SoftwareGraph/Reservations/README.md) · [Testy](../../../../tools/SoftwareGraph/verify_conflicts.py)
