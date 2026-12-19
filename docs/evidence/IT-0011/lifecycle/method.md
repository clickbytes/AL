# K8, P9 · zamknięcie i awaria

Koordynator, 18 grudnia 2026 UTC, po pierwszym echo i S7. Windows x64, .NET 10, Python z psutil. Zawsze nowy katalog wyników i nowy identyfikator instancji. Przykład próby ze zwykłym zamknięciem.

```powershell
rtk proxy python -B tools/r02/lifecycle.py $bundle $result normal --seconds 6
```

Skrypt uruchamia własny proces hosta i prawdziwe okno Avalonia bez aktywacji. Okno tworzy CMD, uruchamia TerminalFixture A i po trzecim tyknięciu kończy się. W trybie crash okno pozostaje otwarte do wymuszonego zakończenia wyłącznie tego procesu przez uchwyt Popen. Od tego momentu liczymy przerwę. Tryb update wymaga innego skrótu obrazu zgodnego klienta. Nowe okno wymaga wskazania konkretnej sesji przez jej GUID. Najpierw potwierdza postęp na ekranie jako obserwator, potem przejmuje sterowanie, zatrzymuje licznik, sprawdza KEY ACK RETURN i jawnie kończy sesję.

W trybie owner zamykamy własny proces właściciela po kontroli żywotności drzewa. Sprawdzamy zakończenie CMD i potomka, potem uruchamiamy nowego właściciela. Oczekujemy innej generacji i pustej listy. Zawsze porównujemy czas startu przez GetProcessTimes po przeliczeniu FILETIME na ticki UTC. Uchwyt obserwacyjny pozostaje otwarty do końca próby. Przerwa ma trwać co najmniej 4 s, tempo minimalne 2 przyrosty/s przy nominalnym okresie 300 ms.

## Pierwsze próby

- [Zwykłe zamknięcie](pair1-normal-01/result.json) i [awaria okna](pair1-crash-01/result.json). Po 6 s licznik wzrósł 3 → 24, epoch 1 → 3. Zgodne identyfikatory i czasy startu. Po [awarii właściciela](pair1-owner-01/result.json) nowa generacja miała 0 sesji. Ten wariant korzystał jeszcze z systemowej konsoli.
- Po dołączeniu OpenConsole.exe powtórzono [zamknięcie](q05-normal-01/result.json), [awarię GUI](q05-crash-01/result.json) i [awarię hosta](q05-owner-01/result.json). W q06 rozszerzono obserwację o uchwyt samego OpenConsole.exe i weryfikację ścieżki. [Awaria GUI](q06-crash-01/result.json) i [awaria właściciela](q06-owner-01/result.json) kończą wszystkie trzy potwierdzone procesy.
- Wcześniejszy szkic skryptu nie był podstawą żadnego pomiaru. Zamieniono go przed pierwszą próbą ze względu na błędny warunek ukończenia trybu hold i inną epokę czasu systemowego. Niezależność recenzji ograniczona. Autor integracji prowadził też pomiar.
