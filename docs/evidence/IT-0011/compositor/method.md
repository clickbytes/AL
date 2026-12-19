# S9 i P10 · klatka kompozytora

Koordynator, 18 grudnia 2026 UTC. Używamy testu okna z [instrumentacją Skia](../desktop/perf.md) oraz osobnego programu [FrameWitness](../../../../tests/Integration/FrameWitness/Main.cpp). Wymagane Visual Studio z C++ i Windows SDK z C++/WinRT. Program rozpoczyna wyłącznie swój proces AL.Desktop z argumentami testowymi w katalogu zestawu laboratoryjnego. Nie przyjmuje identyfikatora cudzego procesu ani okna. Próby wymagają nowego katalogu i nie pracują na sesjach użytkownika.

```powershell
rtk proxy pwsh -NoProfile -File tests/Integration/FrameWitness/build.ps1 -Out $build
rtk proxy python -B tools/r02/compositor.py $lab "$build/FrameWitness.exe" $results
```

[CreateForWindow](https://learn.microsoft.com/en-us/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow) wiąże pomiar z oknem procesu potomnego. [SystemRelativeTime](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.direct3d11captureframe.systemrelativetime?view=winrt-28000) podaje czas QPC renderowania klatki przez kompozytor. Wspólna oś z .NET Stopwatch umożliwia odjęcie chwili przekazania polecenia przez kontrolkę. Eksperyment mierzy od wejścia syntetycznego do obrazu złożonego przez Windows. Nie obejmuje sprzętowej klawiatury, skanowania matrycy ani opóźnienia monitora.

- Wynik próbki to czas pierwszej klatki z co najmniej 100 pikselami właściwego koloru tła znacznika i bez pikseli poprzedniego koloru w kontrolowanym pasku trzeciego wiersza. Kolejne próbki naprzemiennie używają czerwieni i zieleni. Sprawdzamy każdy numer odpowiedzi wewnątrz aplikacji. Żadne przechwycone obrazy nie trafiają do plików. CSV zawiera kolejność, czas i liczebności dwóch kolorów.
- Wymagamy 65 kolejnych numerów, poprawnego piksela Skia, ściśle rosnących offsetów, rosnących czasów kompozytora i dopasowania w przedziale od wejścia do kolejnego wejścia, po odczycie Skia. Brak lub niejednoznaczność zatrzymuje ocenę. Zachowujemy wszystkie wartości, w tym skrajne. P95 to najbliższa ranga. Utracona klatka między obserwacjami może zawyżyć zaobserwowany czas. Sam pomiar angażuje GPU.
- [Pierwsza próba](trial-01.log) nie zwróciła obrazu. Filtr pomijał okno nieobecne na pasku zadań z właścicielem Win32. Usunięto warunek braku właściciela, pozostawiając kontrolę PID przed i po utworzeniu elementu przechwytywania. [Kompilacja](wgc02.log) oraz [kalibracja RC02](trial-02/summary.json) zakończyły się powodzeniem. Wszystkie 65 zmian widoczne na 1721 zarejestrowanych klatkach. Mediana 34,19 ms, p95 39,70 ms, maks. 43,57 ms. Czas względem odczytu piksela Skia wzrósł o 8,57–14,42 ms. To próba metody, jeszcze przed pomiarami końcowymi.

## Zmiana metody przed serią końcową

Wersja [wgc03](wgc03.log) odczytuje dodatkowo siedmiobitowy numer znacznika z pasków w oknie i przekazuje go w kolumnie marker. Pierwszy rekord CSV podaje PID oraz GUID instancji, oba muszą zgadzać się z raportem programu. Wersje testowe tworzą także raport o limicie odczytanym w procesie obciążenia. Po próbach q11–q17 wprowadziliśmy dwie korekty.

- [q11-soft-base](q11-soft-base.log) i q13 nie zawierają w CSV numeru 64. Po odczycie Skia okno znikało przed złożeniem obrazu. Te trzy próby pozostają niepełne. Od q14 czekamy 250 ms po ostatnim odczycie przed zamknięciem okna. To nie zmienia chwili nadania polecenia ani pomiaru obrazu.
- [q15](q15-bundle.log) i [q17](q17-bundle.log) mają wszystkie numery, jednak odpowiednio 38 i 0 były widoczne dopiero po wysłaniu kolejnego polecenia. W q17 pierwsze wejście pojawiło się na ekranie po ok. 144,5 ms, a drugie wysłano już po 141,7 ms. Pierwotne okno dopasowania odrzucało takie opóźnienia. Dla unikalnych numerów usuwamy koniec przedziału wyznaczany przez następne wejście. Wymagamy niemalejącej sekwencji *wszystkich* rozpoznanych numerów, dokładnie zbioru 0–64 oraz pierwszej klatki z danym numerem i prawidłowym kolorem po odczycie Skia. Oryginalny zapis nie jest zastępowany. [Powtórne obliczenie q15](q15-bundle/replay.json) pokazuje maksimum 392,12 ms i [q17](q17-bundle/replay.json) 431,08 ms. Wyniki poprzednio poprawnych prób q11–q17 są identyczne po ponownym obliczeniu.

Pomiar zawiera koszt własnego odczytu piksela na Skia. Liczby FramesReady i FramesDrawn dotyczą różnych offsetów widocznych w oknie obserwacji każdego wejścia. ReadyFramesSkipped zlicza pominięte stany pośrednie. Nie jest licznikiem głębokości sprzętowej kolejki GPU.
