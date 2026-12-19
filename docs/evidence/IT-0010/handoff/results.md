# Przekazanie IT-0010

**8/8 w jednej próbie bez historii rozmowy.** [Warunki oceny](score.md), [notatka](current.md), [zakres](current.scope.json), [manifest](current.json), [podgląd](current.preview.json), [wskaźnik wersji](head.json). Autor notatki oceniał odpowiedź. To próba wznowienia pracy, nie porównanie wydajności modeli.

Po lokalnej publikacji CLI odczytało CURRENT dla ab99d2676efe. Z poprzedniej wersji zachowano 124 wejścia bez zmian. Dodano 163, wycofano z zakresu dwie ścieżki poprzedniego przekazania. Wszystkie 287 skrótów sprawdzono również poza CLI przed publikacją. Brak zapisu w zewnętrznym repozytorium.

Świeży agent wskazał właściwą wersję i AL/task/R01-broker. Rozróżnił decyzję R00 od historycznego FAIL szczytu oraz żywy terminal od modułów b4. Podał różnicę między 16 i 20 połączeniami oraz odzyskanie generacji po około 4 s. Zaproponował powtarzanie obciążenia i odróżnienie przeciążenia od utraty właściciela. Wskazał badanie cofnięcia praw przed R02. Zachował blokadę SG07 i NO_INDEX. Uruchomił obie kontrole offline z kodem 0, przytoczył 47 par lokalnych, 54 odpowiedzi, 12 wyjść i 38 wejść kontroli łączonej. Po jednym punkcie za każde kryterium.

## Przenoszenie między katalogami

[Pierwsza prognoza](scope-test.md) o wystarczalności bieżącego rekordu była błędna. [Pierwszy skrypt](scope-test.log) próbował odczytać JSON z pustej odpowiedzi. Po sprawdzeniu stderr wykryto brak poprzednika. [Powtórka](scope-test-02.log) oraz [dodawanie poprzedników po jednym](scope-test-03.log) potwierdzają wymóg zachowania całego łańcucha. Każdy brak skutkował odmową z kodem 1. Na kopii z czterema rewizjami można było wznowić pracę bez indeksu i historii Git.

Zmiana Measurement.cs oraz dodanie klasy w katalogu Broker dały STALE, brak nagrania dał MISSING. Notatka ukryta we wszystkich trzech przypadkach. Nowy katalog NewFeature poza listą obserwacji zachował CURRENT. Przy tworzeniu nowych modułów rozszerzyć zakres. Następna próba SG powinna sprawdzić wychwytywanie nowych katalogów źródeł z pominięciem bin i obj.

Powtórzenie z katalogu AL, z DLL zbudowaną według [README](../../../../README.md), na niezmienionych 287 wejściach i zachowanych rekordach historii.

~~~powershell
rtk proxy python -B docs/evidence/IT-0010/handoff/scope_test.py $cli
~~~

[Skrypt](scope_test.py) modyfikuje tylko własny tymczasowy katalog. Wskaźnik przypięto do ocenionej wersji.
