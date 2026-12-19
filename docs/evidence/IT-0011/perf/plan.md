# T10 i P10 · protokół pomiarów końcowych

18 grudnia 2026 UTC. Koordynator po K9 i S9. [Identyfikacja publikacji, narzędzi i przedziałów](protocol.json). Kandydat RC06, katalog lab zawiera identyczne EXE właściciela i okna jak app. Przed każdą fazą sprawdzamy pełny inwentarz lab i comparison oraz skróty FrameWitness i narzędzi. Dane wyłącznie z nowych katalogów. Jedna stacja Windows x64, 16 procesorów logicznych. Bez równoczesnych testów obciążenia i bez aktywnego okna użytkownika w pomiarze. Nie zakładamy wyłączności sprzętu ani braku pracy Windows w tle.

## 21:11:08–21:24:08 UTC · T10

1. Dwadzieścia kolejnych startów cold-process na stacji. Nowy GUID, nowy właściciel uruchamiany przez GUI, nowa powłoka i okno. Przed kolejnym startem oczekiwanie na wyjście właściciela. Systemowy cache dysku pozostaje zachowany.
2. Warm na tej samej stacji. Uruchomienie właściciela i jednego okna poza próbą. Następnie dwadzieścia nowych okien i powłok przy nieprzerwanej tożsamości właściciela. W obu seriach liczymy od chwili przed uruchomieniem procesu do narysowania pierwszego promptu CMD z aktywnym prawem pisania. Start w trybie diagnostycznym automatycznie otwiera terminal. Zwykłe uruchomienie pozostawia użytkownikowi wybór sesji. Pamięć procesów i GPU mierzymy po gotowości.
3. PERF-02 obejmuje osobne okno z jednym CMD bez obciążenia. Po co najmniej 30 s stabilizacji 81 odczytów co sekundę. Każdy obejmuje prywatną pamięć, RSS, uchwyty i czas CPU procesu. Osobno klient, właściciel, OpenConsole i CMD. PDH dla okna co 10 s, 9 prób. Podajemy pokrycie, a przy braku instancji licznika brak danych. Nie dodajemy pamięci współdzielonej GPU do RSS.
4. Dodatkowe 20 par na świeżym profilu. Każda w nowym gościu Windows Sandbox z wyłączonymi siecią, schowkiem i vGPU. Pierwsze otwarcie kontra drugie w tym samym gościu. Poza czasem startu aplikacji pozostają tworzenie gościa, kopiowanie i kontrola skrótów. Środowisko bez współdzielonego .NET, inna grafika i zegar. Osobno od stacji. Ani próba pierwszego użycia profilu, ani cold-process nie symulują całkowitego opróżnienia pamięci podręcznej po rozruchu sprzętu.

## 21:24:08–21:35:08 UTC · P10

Sześć bloków ABBA. A z ochroną 5% CPU, B bez tego limitu, pozostałe ograniczenia zachowane. 12 osobnych uruchomień na wariant, w każdym 65 oznaczonych wejść po co najmniej dwóch sekundach stabilizacji. Identyczny TerminalFixture. Sprawdzamy efektywny limit w grupie procesu. Czas od przekazania tekstu do kontrolki aż do rozpoznania właściwego numeru i tła przez [Windows Graphics Capture](../compositor/method.md). Ślad odróżnia zapis do hosta, odebranie ramki z odpowiedzią, rysowanie, odczyt piksela Skia i prezentację w kompozytorze. Czasy wszystkich obserwowanych klatek są w frames.csv. PendingBefore i PendingAfter opisują kolejkę wejścia, FramesReady i FramesDrawn odrębne offsety przekazane do prezentacji. To pomiar programowy. Nie obejmuje matrycy ani klawiatury fizycznej.

## Kontrola i odtworzenie

~~~powershell
rtk proxy python -B tools/r02/measure.py $stage $witness T10
rtk proxy python -B tools/r02/measure.py $stage $witness P10
~~~

Komendy dotyczą tej rejestracji, w oddzielnych procesach i przy wolnym katalogu docelowym. Poza wskazanymi godzinami dodaj w obu poleceniach --trial z tą samą nową ścieżką. [Próba generalna](../calibration/windows-01/summary.json) objęła po dwa starty każdego rodzaju, jeden okres bezczynności i jeden blok ABBA. Instalacje sterowników, manipulowanie cache, zamykanie cudzych procesów i zmiany globalne nie wchodzą w procedurę.

Skrypt zapisuje granice UTC i zegar monotoniczny dla każdego wywołania. Weryfikator kontroluje też kolejność rzeczywistych znaczników QPC programu na stacji. Zapis spoza okna lub nakładanie unieważnia stwierdzenie o zachowaniu harmonogramu. Zachowujemy wynik i opisujemy odstępstwo. Brak identyfikacji, brak próbki lub utrata numeru wymaga oddzielnej oceny i nie daje automatycznego PASS. P95 metodą najbliższej rangi po połączeniu wszystkich pojedynczych obserwacji w danej grupie. Pokazujemy medianę, p95 i maksimum bez przycinania. Oczekiwania optymalizacyjne to 100 MiB pamięci prywatnej okna, 500 ms gotowości i 50 ms p95 do obrazu. Każde przekroczenie zostanie zgłoszone.
