# R06 · uzgadnianie wyniku wznowienia

Kontrakt w `AL.Discovery` odczytuje potwierdzenie od uwierzytelnionego właściciela dla konkretnego żądania i tokenu rezerwacji. Sprawdza aktualną tożsamość adaptera i generację właściciela przed odczytem i po nim. Dla `Reserved` i `Unknown` zwraca projekcję przejścia. Bez odpowiadającego potwierdzenia rekord pozostaje w swoim stanie.

Magazyn SQLite może odczytać istniejącą próbę w trybie tylko do odczytu. Warunkowa aktualizacja wymaga zgodności klucza źródłowej sesji i generacji, skrótu kontekstu, tokenu rezerwacji i poprzedniego stanu. Brak pliku lub pasującego wiersza pozostawia magazyn bez zmian. Udane przejście kończy próbę jako `Started` lub `NotStarted`.

Oba zestawy Release przeszły. Testy obejmują zmianę żądania, referencji, tokenu, adaptera i generacji, zmianę właściciela podczas odczytu oraz zachowanie stanów końcowych. W SQLite osiem równoczesnych aktualizacji przez osobne połączenia dało dokładnie jednego zwycięzcę. Po otwarciu bazy od nowa koordynator zwrócił zapisany wynik bez kolejnego uruchomienia.

~~~powershell
rtk proxy dotnet run --project tests/Unit/AL.Discovery.Resume.Tests -c Release
rtk proxy dotnet run --project tests/Unit/AL.Workspaces.Tests -c Release
~~~

Host ma ograniczony rejestr potwierdzeń w pamięci, przypisany do generacji właściciela. Rejestr wprowadza `Unknown` przy wejściu w granicę uruchomienia. Wynik może zmienić tylko wiarygodne potwierdzenie zgodne z uwierzytelnionym kontekstem, pełnym żądaniem i tokenem. Limit domyślny wynosi 128 wpisów. Zapełnienie blokuje nową próbę i zachowuje istniejące potwierdzenia. Zmiana właściciela nie przenosi wpisów.

W testach Release właściciela 32 współbieżne zgłoszenia tej samej próby dały jedno dopuszczenie. Dwa sprzeczne wyniki nie mogły oba zmienić potwierdzenia. Test odrzuca m.in. inne konto, projekt, instalację, referencję, token i zastąpionego właściciela.

Pozostaje zweryfikowany adapter oraz podpięcie rejestru do rzeczywistej granicy efektu, uwierzytelnionego transportu i warunkowego zapisu SQLite. Obecny transport uwierzytelnia proces klienta, a rejestr wymaga jeszcze kontekstu konta i projektu ustalonego przez adapter. Próby korzystają z kontrolowanych danych. R06 pozostaje otwarte.

[Lokalna próba Codex App Server](codex-app-server.md) potwierdziła strukturę połączenia i odczyt stanu konta bez poświadczeń. Próba nie wykonywała wznowienia.
