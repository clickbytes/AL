# Następna iteracja IT-0010B

Kontynuacja [wyników](results.md) oraz [próby przenoszenia przekazania](handoff/results.md). Zakres proponowany do doprecyzowania przed pomiarem. Bez zmiany [specyfikacji](../../../START.MD).

| Kolejność | Odpowiedzialność | Sprawdzalny wynik |
|---|---|---|
| 1 | Prowadzący | Odczyt CURRENT, audyt b4, osobna wersja dowodów. Utrzymać wersję b4 jako bazę. |
| 2A | AL, testy transportu | Na własnej instancji z kontrolowanym czasem pracy powtórzyć nasycenie 16 + 4 w kilku falach. Porównać opóźnienie powrotu, uchwyty, zużycie pamięci i wyniki prawidłowych klientów pomiędzy falami. Sprawdzić stop i brak niejawnego ponowienia pomiaru. |
| 2B | AL, kontrakt uprawnień | Osobny test polityki odczytu i zapisu. Sprawdzić odmowę po zmianie praw między odczytem i wykonaniem oraz po ponownym połączeniu. Uwzględnić zaufanie do obrazu managed. |
| 2C | SoftwareGraph | Na kopii bieżącego przekazania wychwycić nowy katalog modułu. Sprawdzić fałszywe alarmy bin i obj. Przed zapisem różnych zadań porównać deklarowane pliki. |
| 3 | Prowadzący i recenzent | Odtworzyć kontrprzykłady na bazie i kandydacie. Sprawdzić oba warianty publikacji i przekazanie. Dopiero po ocenie IPC-01 i IPC-02 rozstrzygnąć wejście do R02. |

Dla CodeGraph wykonać próbę CG05–06 na rzeczywistym indeksie po decyzji użytkownika. Przy braku indeksu pozostawić jawne NO_INDEX. Nie wyprowadzać z niego wniosku o liczbie konsumentów ani poprawności zmian.
