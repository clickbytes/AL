# IT-0010B · G1

**G1 PASS w zakresie lokalnego R01 na Windows x64.** 18 grudnia 2026, 18:34 UTC. IPC-01 i IPC-02 spełniają kryteria zachowania w opisanym zakresie. Można rozpocząć IT-0011. T2 w pierwotnym wariancie wielokrotnej niepełnej transmisji pozostaje OPEN. [Wyniki](results.md) · [Plan](../../plans/IT-0010B-IT-0011.md) · [Dziennik](checkpoints.md) · [Warunki §13 i §14](../../../START.MD)

## Zakres odbioru

Wymagania dotyczą lokalnego hosta Windows x64, dwóch statycznych modułów oraz istniejącego kontraktu status i measure. Nie autoryzują uruchamiania dowolnej powłoki w imieniu klienta. Rozszerzenie IPC o odrębne EXE, sterowanie PTY lub dostęp do sesji wymaga odrębnego sprawdzenia tożsamości i prawa do konkretnego zasobu.

| Warunek | Dowód |
|---|---|
| R01 z §13 | [Pełny przebieg b9](rebuild-b9-01.log) obejmuje kompozycję, diagnostykę dwóch rzeczywistych modułów, sprawdzanie wersji, brak ścieżki refleksyjnej JSON, aplikację managed i Native AOT. Nie przenosiliśmy zmian do ModuleApps. |
| Regresja | [Odtworzenie](audit-b9.log) potwierdziło 47 par lokalnych, 54 wyniki wyścigów, 12 wyjść i uruchomienie na czystym obrazie. Wznowienie przez inną generację nie jest możliwe na podstawie starego uchwytu. |
| IPC-01 | [Rozliczenie](transport/replay-b9.json) potwierdziło jawną odmowę nadmiaru, dostępność statusu podczas pracy oraz utrzymanie aktywnej pracy po upływie budżetu. [Powroty odbiornika](transport/receiver-b9.json) potwierdzają oba adresy w tej samej generacji po każdej z 30 prób na tryb. [Niezależna ocena](review/transport-b8.md). |
| IPC-02 | [Diagnoza na publikacjach](policy/selfcheck-b9.json) potwierdza odrzucenie uszkodzonej i nadmiarowej ramki oraz niespójnego PID przed skutkiem. Próby innego obrazu, wersji i generacji są w logu pełnego przebiegu. [Zarządzanie prawami](policy/b9.jsonl) i [testy kolejki](build/b9-aot-suite.log) potwierdzają ograniczenie przed wykonaniem, także po reconnect. [Niezależna ocena](review/auth-b8.md). |
| SoftwareGraph | [Wynik osobny](sg-results.md). Zmiany zakresu i wykrywanie kolizji objęte próbami. NO_INDEX, SG06 nadal otwarte, SG07 wstrzymane. |

[Audyt końcowy](all-b9.log) potwierdził zgodność obu trybów, spójność plików z publikacjami i odtworzenie przebiegów. [Pomiary ciągłości](series/continuity-results.md) nie wykazały sygnału regresji. W dodatkowej serii [336 poprawnych odpowiedzi](series/candidate-b9.log) właściciele wyszli samodzielnie.

## Zmiana metody i granice dowodu

Pierwotna macierz **T2 pozostaje OPEN w wariancie powtarzanych niekompletnych transmisji**. Automatyczna kontrola przerwała ten kierunek pracy. W [kontrakcie](contract.md) rozdzieliliśmy pytania o czas wymiany, kolejkę, dostępność i cykl życia połączeń. Następnie [recenzja b7](review/gate-transport.md) wykazała, że same próby w pamięci nie wystarczą do potwierdzenia ponownego nasłuchu.

[Próba odbiornika](transport/receiver-results.md) obejmuje realne połączenia i ponowne przyjmowanie klientów na Windows. Dane od klientów są kompletne. Test opóźnia odczyt wewnątrz własnego odbiornika. Jądro systemu nie oczekuje wtedy na brakujące bajty. Ten ostatni przypadek jest objęty jednorazową regresją obu kompilacji. Nie można z niej wyprowadzić rozkładu czasu powrotu po wielu takich przypadkach ani gwarancji dostępności przy stałej zajętości obu adresów. Wynik owner_busy opisuje zaobserwowany znacznik przy nieudanym połączeniu. Nie potwierdza zdrowia procesu.

Cofnięcie dostępu obejmuje pracę jeszcze nierozpoczętą. Brak odpowiedzi po wysłaniu operacji może oznaczać nieznany skutek. Nie ma ponowienia po wysłaniu, gwarancji wycofania ani trwałego rejestru do deduplikacji po restarcie. Tożsamość bieżącego procesu nie poświadcza integralności wszystkich plików wdrożenia.

Decyzja prowadzącego po [ponownej ocenie transportu](review/transport-b8.md) i [polityki](review/auth-b8.md). Kryterium dopuszczenia do R02 jest funkcjonalne. Potwierdziliśmy dostępność przy pracy samych pomiarów, jawną odmowę nadmiaru, zachowanie miejsca działającego handlera oraz powrót w tej samej generacji po każdej z powtarzanych pauz odbiornika. Rozdzielone obserwacje uważam za wystarczające do pracy nad lokalnym prototypem. Nie dają one podstaw do deklarowania odporności na celowe wyczerpanie zasobów. Recenzenci weryfikowali b7 i b8. Dla b9 prowadzący ponownie sprawdził wyniki i jedyny zmieniony plik produktu, IpcDiagnostics.cs. Niezależny przegląd nie obejmował uruchomienia całej b9 przez recenzentów.

## Warunki powrotu do R01

Powrócić do R01, jeśli poprawny status zostanie zablokowany przez same pomiary, klient automatycznie powtórzy wysłaną operację, aktywny handler zwolni miejsce przed zakończeniem, ustawienia praw zostaną pominięte przed skutkiem lub zmiana klienta wymusi zrezygnowanie z uwierzytelnienia. Zachować pierwszą niezgodność, wykonać audyt archiwalny i powtórzyć na czystej kompilacji z nowym identyfikatorem.
