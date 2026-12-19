# IT-0010 · wyścig klientów AL

Plan przed pomiarem, 18 grudnia 2026. Punktem odniesienia jest [lokalny kontrakt IT-0009](../../IT-0009/results.md). Tamte wywołania nie sprawdzały współdzielenia właściciela.

Na Windows x64, Python 3.10+, z katalogu repozytorium

```powershell
rtk proxy python -B tests/Integration/broker_race.py MANAGED_EXE AOT_EXE NEW_FOLDER
rtk proxy python -B tests/Integration/broker_race.py NEW_FOLDER
```

1. Najpierw managed, następnie AOT. Trzy rundy na wariant. Nowy losowy GUID instancji w każdej rundzie ogranicza ryzyko trafienia na istniejącą instancję. Osiem wątków zwalnianych wspólną barierą uruchamia osiem procesów. Jeden wykonuje status, siedem mierzy różne siatki, w tym oba krańce zakresu. Wymagamy wspólnej części ośmiu przedziałów wywołań mierzonych przez runner.
2. Oczekujemy kodu 0, pustego stderr i dokładnie jednego obiektu JSON z poprawnym wynikiem dla danego klienta, właściwą instancją, unikatowym identyfikatorem żądania oraz wspólnym PID i GUID generacji. Porównujemy pola i typy z kontraktem IT-0009, niezależnie od kolejności kluczy.
3. Po odpowiedziach otwieramy PID z prawami zapytania i synchronizacji. Sprawdzamy obraz EXE, aktywność i samoczynne zakończenie z kodem 0 na tym samym uchwycie. Następnie pojedynczy status tej samej instancji ma dać nową generację. Powtarzamy kontrolę procesu. System może ponownie przydzielić PID.
4. Limit awaryjny 20 s na komendę i osobno 20 s na obserwację wyjścia. Nie kończymy właściciela. Pierwsze niepowodzenie zatrzymuje dalsze próby. Tylko nowy katalog, bez nadpisywania. Zachowujemy skróty EXE, dane klientów i obserwacje wyjść bez ścieżek lokalnych. Replay sprawdza kompletność i zgodność zapisanych danych bez uruchamiania EXE.

Sukces wymaga 6 pełnych rund, 54 poprawnych odpowiedzi i 12 potwierdzonych wyjść. Czasy z zegara monotonicznego obejmują narzut uruchamiania klienta. Czas obserwacji wyjścia zależy od chwili otwarcia procesu. Nie ustalamy progu wydajności. Współbieżność wywołań nie dowodzi jednoczesności pracy handlerów. Obserwacja odpowiedzi nie wyklucza krótkotrwałych dodatkowych procesów ani nie dowodzi odporności na podszywanie się.
