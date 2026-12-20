# M1 · tworzenie i rezerwacje

[Klient](../../../../../src/Sessions/AL.Session.Client/SessionClient.Creation.cs) mapuje pięć żądań. [Handler](../../../../../src/Apps/AL.SessionHost/Sessions/SessionCreationHandler.cs) obsługuje `create`, `create.domain`, `create.folder`, `create.cli` i `create.extension`. Istniejące metody delegują do typowanych wywołań. Klient nie wybiera tożsamości w kontrakcie modułu.

[PendingSession](../../../../../src/Apps/AL.SessionHost/Sessions/PendingSession.cs) jest właścicielem rezerwacji i ewentualnego procesu do chwili publikacji. Klucz przydziału jest niezależny od zwróconego ID terminala. Błąd startu albo konflikt identyfikatora zwalnia tylko zasoby nieudanej próby. Proces uruchamia się poza blokadą przydziału. Po publikacji odłączenie klienta pozostawia miejsce zajęte aż do sprzątnięcia procesu.

| Próba | Wynik |
|---|---|
| [Macierz v1](../../../../../tests/Unit/Sessions/AL.Session.Client.Tests/ControlCompatibilityChecks.cs) | 81 ramek metod dotychczasowych i 81 typowanych na przebieg. Porównanie całych bajtów, unikalne ID, bez połączenia z kanałem danych. |
| [CreationChecks](../../../../../tests/Unit/Apps/AL.SessionHost.Tests/CreationChecks.cs) | Debug i Release zaliczone. Wspólne 8 miejsc, do 4 w background, rywalizacja, odmowa przed uruchomieniem, błąd startu i powtórzone ID. |
| Paczka B, `admission.py`, `probe.py terminal` i `probe.py ownership` | Zaliczone na Windows x64. Zweryfikowano też kanały i ścieżkę utrzymania powłoki po rozłączeniu. |

Weryfikacja ramek korzysta z kontrolowanego potoku i sztucznych danych. Osobną próbą interoperacyjności jest klient A uruchamiany przeciw hostowi B w serii RPC. Ta próba nie obejmuje każdej permutacji klienta i dostawcy.
