# IT-0010 · broker po rozgrzaniu

Plan przed próbą, 18 grudnia 2026. [START.MD §14](../../../../START.MD). IT-0009 uruchamiał jednorazowe polecenia. Tu bazą jest bieżąca publikacja managed, kandydatem Native AOT. Hipoteza robocza przewiduje niższą medianę prywatnej pamięci rezydentnej w AOT. Osobno porównać obie publikacje do celów orientacyjnych.

Z katalogu AL, Python 3.10+ x64 na Windows obsługującym PROCESS_MEMORY_COUNTERS_EX2

```powershell
rtk proxy python -B tests/Integration/broker_idle.py MANAGED_EXE AOT_EXE NEW_FOLDER
rtk proxy python -B tests/Integration/broker_idle.py NEW_FOLDER
```

1. Kolejno managed i AOT, po jednym procesie serwera z nowym GUID, bez okna. Automatyczne wyjście po 80 s bezczynności. Po 2 s pojedyncza próba statusu ma zwrócić PID uruchomionego serwera i poprawny stan modułów. Po wyjściu klienta co najmniej 8 s rozgrzewki. Bez dalszych klientów, GUI, PTY i opcjonalnych workerów.
2. Na uchwycie procesu zebrać 61 próbek w odstępach co najmniej 1 s. Zapisać czasy monotoniczne i liczniki. Liczba aktywnych procesorów logicznych ze wszystkich grup Windows ma pozostać stała. Jej zmiana unieważnia porównanie. Odnotować czas i kod samoczynnego wyjścia, bez wymuszania końca. Limit 20 s dla statusu i 100 s od zakończenia statusu na całość obserwacji.
3. PERF-01 interpretujemy tu jako prywatny working set (PrivateWorkingSetSize). Porównać maksimum z próbek do 30 MiB, 1 MiB = 2²⁰ B. Osobno PrivateUsage (prywatny commit) oraz WorkingSetSize (RSS wraz ze stronami współdzielonymi). Nie sumować. Zakres dotyczy próbek, nie szczytu między odczytami.
4. Dla PERF-03 porównać średnią z całego przedziału do 0,2% hosta. CPU = 100 × przyrost sumy czasów kernel i user z GetProcessTimes / rzeczywisty czas monotoniczny / liczba procesorów logicznych. Liczniki mają jednostkę 100 ns i ograniczoną rozdzielczość. Zerowy przyrost nie oznacza braku pracy.
5. Osobno w każdym wariancie raportować min, medianę, p95, p99 i max dla pamięci i CPU z odcinków. Percentyle p95 i p99 według rangi zaokrąglonej w górę. Próbek jednego procesu nie traktować jako niezależnych uruchomień. Podać błędy statusu i wyjścia. Niepowodzenie kontroli zatrzymuje próbę. Brakująca lub niepełna seria nie daje wyniku.

Surowe dane w nowym katalogu. Replay oblicza statystyki od początku bez uruchamiania binariów. AL nie ma tu rewizji Git, identyfikujemy EXE oraz zarządzany DLL przez SHA-256. Toolchain i zależności uzupełniają logi publikacji IT-0010. Rejestr sterowników opisuje zainstalowane karty, rozdzielczość dotyczy głównego ekranu widzianego przez runner. Tło hosta pozostaje niekontrolowane. Wyłącznie pomiar procesu brokera. Aktywne i nieaktywne okno, odświeżanie oraz GPU pozostają **NOT RUN**. Wynik nie rozstrzyga budżetu całej aplikacji.
