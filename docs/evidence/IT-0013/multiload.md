# IT-0013 GOV4 · pomiar dwóch obciążonych sesji

## Metoda

Klient Native AOT uruchomił dwie sesje CMD oraz po jednym procesie `TerminalFixture.exe` w każdej. Każdy fixture uruchomił jeden wątek obciążenia na maksymalnie 45 s. Próba wymagała potwierdzenia `LOAD READY cpu=500` z obu fixture. Po 2 s stabilizacji klient zmierzył różnicę liczników czasu CPU całych zadań w oknie około 8 s. Następnie zmienił limit obu sesji na 350 punktów bazowych CPU hosta, odczekał 2 s i powtórzył pomiar. Odczyty przed i po każdym oknie potwierdzały limit zadany i odczytany przez adapter oraz dwa aktywne procesy na sesję.

Licznik na sesję dzielono przez czas między środkami zapytań pomiarowych i sumowano obie wartości. Jednostką jest wykorzystany rdzeń logiczny. Oba warianty zachowały ograniczenie CPU. Przebieg nie mierzył opóźnień GUI.

~~~powershell
rtk proxy powershell -NoProfile -File tests/Integration/DomainLoad/run.ps1 -Lab artifacts/IT-0013-admission/lab
~~~

[Program próby](../../../tests/Integration/DomainLoad/Program.cs) korzysta z istniejącego klienta sesji. [Skrypt](../../../tests/Integration/DomainLoad/run.ps1) kopiuje pakiet do katalogu tymczasowego, publikuje klienta i przypina jego hash jako odrębny build testowej roli `AL.SessionProbe.exe` tylko w kopii. Używa nowej instancji hosta. Oryginalny host i fixture zachowują pliki z pakietu.

## Pakiet IT-0013-admission

PASS. Windows x64, 16 procesorów logicznych. Host `3943e2be37d64b9b7a692e944c895a3acc39a8f86149fd796bf71204a203355c`, fixture `f43fe51593faee855ced9d27259217d9a12d8cf576af9a89b8a99d6205e6164f`.

| Limit na sesję | Sesja A, czas okna / CPU | Sesja B, czas okna / CPU | Suma rdzeni logicznych |
|---|---:|---:|---:|
| 500 | 8,0022 s / 6,4062 s | 8,0022 s / 6,4688 s | 1,6089 |
| 350 | 8,0126 s / 3,8750 s | 8,0126 s / 4,1250 s | 0,9984 |

Drugi pomiar wyniósł 62,06% pierwszego. Oba zadania nadal zużywały CPU. Klient zakończył obie sesje, a lista hosta była pusta. To wynik pojedynczej próby dwóch limitów lokalnych, z pomiarem w kolejności 500 → 350. Surowe dane w `%TEMP%\AL-DomainLoad-929a8294-870d-4abe-8af6-d3585d67fd75\multiload.log`.

## Pakiet IT-0013-domains

PASS. Ten sam przebieg utworzył sesję A w domenie `local` przez dotychczasowe `create` i sesję B w `background` przez `create.domain`. Odczyt `domains` przed i po pomiarze wykazał rezerwacje root/local/background równe 2/1/1. Po zakończeniu sesji rezerwacje wyniosły 0/0/0 i lista sesji była pusta.

~~~powershell
rtk proxy powershell -NoProfile -File tests/Integration/DomainLoad/run.ps1 -Lab artifacts/IT-0013-domains/lab -Domains
~~~

Windows x64, 16 procesorów logicznych. Host `07604ac5963ef2f9b20ea2d759cd28c4e2002c26b418a643b55aaa57fa41c8e2`, fixture `5e5ebd8922a7244dc2f0ec274b74c5d17327bc2285fb09b9d636190e9061f992`.

| Limit na sesję | Sesja local, czas okna / CPU | Sesja background, czas okna / CPU | Suma rdzeni logicznych |
|---|---:|---:|---:|
| 500 | 8,0102 s / 6,5000 s | 8,0100 s / 6,5312 s | 1,6269 |
| 350 | 8,0087 s / 4,2812 s | 8,0088 s / 4,2344 s | 1,0633 |

Drugi pomiar wyniósł 65,36% pierwszego. Próba wykazuje wspólne rozliczenie rezerwacji i zmianę dwóch limitów lokalnych pod obciążeniem. Surowe dane w `%TEMP%\AL-DomainLoad-dee37347-9b51-4053-8545-576ba56a875d\multiload.log`.
