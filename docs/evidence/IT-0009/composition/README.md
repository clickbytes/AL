# IT-0009 · kontrola kompozycji statycznej

2026-12-18, .NET SDK 10.0.403. Przed próbą brakowało wewnętrznego cyklu życia w src. [Kompilacja Release](build.txt) zakończyła się bez ostrzeżeń i błędów. [Wynik](test.txt) obejmuje 32 przypadki, w tym 21 odrzuconych grafów. Ostatni wiersz potwierdza zakończenie całej próby. Program testowy linkuje te same pliki Composition co host.

## Powtórzenie z katalogu AL

```powershell
rtk proxy dotnet build tests/Unit/AL.Composition.Tests -c Release --artifacts-path "$env:TEMP\AL-IT0009-composition"
rtk proxy dotnet "$env:TEMP\AL-IT0009-composition\bin\AL.Composition.Tests\release\AL.Composition.Tests.dll"
```

## Wnioski i zakres

- Dla tej próby wersja ma postać trzech liczb dziesiętnych bez zbędnych zer wiodących. Nazwy rozróżniają wielkość liter, wykluczają białe i sterujące znaki. Reguły pojedynczego deskryptora izoluje DescriptorValidator. Zmiana składni wersji dotyczy walidatora oraz prób wersji w GraphTests.
- ModuleGraph wymaga jednego dostawcy danej możliwości. Requires tworzy zależność również bez jawnego DependsOn. Cykl mieszany i brak możliwości przerywają kompozycję przed pierwszą fabryką.
- ModuleHost zarządza utworzonymi instancjami przez IModuleLifetime. StopAsync musi obsłużyć również brak startu po anulowaniu w fabryce oraz częściowy start. Błędy zatrzymania są zbierane w odwrotnej kolejności uruchamiania. W razie błędu wycofania wyjątek startu jest pierwszy w AggregateException.
- Przyjąć do integracji lokalnej. Kolejność przejść sprawdzono przez kontrolowane wstrzymanie startu i kończenia. Kontrakt zakłada współpracujące moduły, które nie czekają na zamknięcie własnego hosta wewnątrz metod cyklu życia. Get nie przedłuża życia instancji. Właściciel kończy używanie modułów przed zamknięciem hosta.
- Próba autora obejmuje managed. Oddzielnej oceny wymagają publikacja Native AOT, zgodność działania właściwego hosta i niezależny przegląd według [planu](../plan.md).
