# T10 i P10 · pomiary RC06

18 grudnia 2026 UTC. Koordynator po K9 i S9. [Procedura](plan.md) · [zamrożone wejścia](protocol.json) · [środowisko](T10.json) · [kolejność T10](T10.jsonl). Windows 10 x64 19044, 16 procesorów logicznych. Zaokrąglenia w tabelach do dwóch miejsc. P95 wyznaczony metodą najbliższej rangi. Bez przycinania obserwacji. Nie dołączono kalibracji.

## PERF-02 · jedno okno i CMD

Cel 100 MiB prywatnej pamięci procesu okna spełniony we wszystkich 81 obserwacjach. Margines względem maksimum to 1,91 MiB. **Cała sesja przekracza 100 MiB** po doliczeniu właściciela, OpenConsole i powłoki. Suma w każdym momencie powstaje z jednej próbki, przed wyznaczeniem statystyk. [Dane co sekundę](rc06-idle/memory.jsonl), [przypisanie procesów](rc06-idle/run.json), [podsumowanie](rc06-idle/summary.json). Po rozgrzaniu co najmniej 30 s okres obserwacji wyniósł 80 s.

| Proces | Prywatna MiB mediana / p95 / max | RSS MiB mediana / p95 / max | Uchwyty mediana / p95 / max | CPU całej stacji % |
|---|---:|---:|---:|---:|
| AL.Desktop | 96,52 / 97,90 / 98,09 | 74,64 / 76,00 / 76,15 | 564 / 566 / 566 | 0,14038 |
| AL.SessionHost | 7,30 / 8,19 / 8,26 | 14,76 / 15,64 / 15,75 | 224 / 224 / 224 | 0,00122 |
| OpenConsole | 1,97 / 1,97 / 1,97 | 8,83 / 8,83 / 8,83 | 143 / 143 / 143 | 0 |
| CMD | 2,07 / 2,07 / 2,07 | 4,82 / 4,82 / 4,82 | 75 / 75 / 75 | 0 |
| Razem w tej samej próbce | 107,87 / 110,14 / 110,40 | — | — | — |

PDH dostarczył 9/9 odczytów GPU procesu okna. Mediana, p95 i maksimum miały w każdej kategorii tę samą wartość. Współdzielona 3,12 MiB, dedykowana 34,52 MiB, zadeklarowana 38,75 MiB. Te liczniki opisują różne aspekty alokacji. Nie dodajemy ich do siebie ani do RSS. Wynik CPU wynika z różnicy skumulowanego czasu procesu, wartość 0 oznacza brak mierzalnego przyrostu. [Po odłączeniu GUI](../lifecycle/endurance.md) pamięć hosta wymaga osobnego badania.

## PERF-04 · gotowość wejścia

Cel 500 ms na stacji spełniony w 40/40 przypadków. Od chwili przed uruchomieniem procesu do narysowania promptu CMD z prawem pisania. Terminal otwierany automatycznie w trybie pomiarowym. W zwykłym oknie wyboru powłoki dokonuje użytkownik. Zimny proces nie wymagał opróżniania cache dysku. Oddzielny start przygotowawczy warm nie wchodzi do 20 prób.

| Stacja | Liczba | Mediana ms | p95 ms | Maksimum ms |
|---|---:|---:|---:|---:|
| [Nowe okno, właściciel i CMD](rc06-cold-process/samples.jsonl) | 20 | 283,55 | 313,53 | 321,75 |
| [Nowe okno i CMD przy działającym właścicielu](rc06-warm/samples.jsonl) | 20 | 255,22 | 277,47 | 278,12 |

W obu seriach 20/20 odczytów pamięci po gotowości oraz 20/20 dostępnych liczników GPU. [Cold-process](rc06-cold-process/summary.json) i [warm](rc06-warm/summary.json) obejmują początek działania okna. Pomiar po stabilizacji jest w PERF-02.

### Świeży profil w Windows Sandbox

20 odrębnych gości, 20 identyfikatorów instancji, raportowana wersja 10.0.19041.0. W każdym brak polecenia dotnet i współdzielonego runtime. Drugi start w tym samym gościu korzystał z tego samego właściciela. W każdej parze drugi start był szybszy, po zakończeniu odnotowano wyjście właściciela. [Wszystkie pary](../sandbox/rc06-starts/) · [pierwsza](../sandbox/rc06-starts/guest-00.json) · [ostatnia](../sandbox/rc06-starts/guest-19.json).

| Gość | Liczba | Mediana ms | p95 ms | Maksimum ms |
|---|---:|---:|---:|---:|
| Pierwszy start w profilu | 20 | 317,06 | 373,67 | 376,04 |
| Drugi start | 20 | 231,29 | 239,34 | 239,65 |

Sieć, współdzielony schowek i vGPU wyłączone. Zegary mierzą uruchomienie aplikacji wewnątrz systemu gościa, po przygotowaniu środowiska oraz kopiowaniu i sprawdzeniu plików. Nie porównujemy ich z czasem tworzenia całej maszyny wirtualnej. [T10 zakończone](T10.log) z zapasem 80,52 s przed początkiem kolejnego okna.

## PERF-05 · od wejścia kontrolki do obrazu WGC

[Zapis P10](P10.jsonl) obejmuje sześć bloków ABBA od 21:24:08,101 do 21:31:25,772 UTC, po zakończeniu T10 o 21:22:47,477. [Świadek](../compositor/method.md) odczytuje identyfikator wejścia i kolor z okna wskazanego procesu. Zegar startuje przy przekazaniu syntetycznego wejścia do TerminalView.DispatchInputAsync. Punkt końcowy to znacznik klatki Windows Graphics Capture. Pomiar nie obejmuje drogi od fizycznego naciśnięcia klawisza do kontrolki ani czasu świecenia matrycy. [Pełna agregacja](summary.json) · [ponowne obliczenie](../review/final-summary.log) · [wykonanie wszystkich przebiegów](P10.log).

| Wariant | Wejścia | Mediana ms | p95 ms | Maksimum ms | >50 ms | >100 ms |
|---|---:|---:|---:|---:|---:|---:|
| A · limit CPU 5% | 780 | 34,19 | 42,72 | 625,01 | 19 | 10 |
| B · bez tego limitu | 780 | 33,86 | 40,02 | 50,33 | 1 | 0 |

Cel p95 do 50 ms po połączeniu obserwacji w każdej grupie spełniony. P95 pojedynczych uruchomień mieściło się w zakresie 38,14–50,85 ms w A i 37,68–42,29 ms w B. Dwa z dwunastu uruchomień A przekroczyły 50 ms przy p95, odpowiednio [50,8537 ms](rc06-12-lab/summary.json) i [50,0276 ms](rc06-21-lab/summary.json). W B żadne. A i B w tej sekcji oznaczają warianty limitu CPU niezależne od dodatkowego eksperymentu sprzątania sesji.

| Czas skumulowany od wysłania | A mediana / p95 / max ms | B mediana / p95 / max ms |
|---|---:|---:|
| Koniec zapisu | 0,31 / 0,42 / 3,85 | 0,31 / 0,43 / 2,22 |
| Gotowa ramka terminala | 16,50 / 16,97 / 604,96 | 16,50 / 16,81 / 20,45 |
| Rysowanie | 21,85 / 25,62 / 613,48 | 21,79 / 25,15 / 28,64 |
| Odczyt piksela Skia | 23,69 / 28,64 / 614,75 | 23,73 / 27,63 / 34,65 |

WGC zapisał 21 296 klatek w A oraz 21 148 w B. Kolejka wejścia w punktach PendingBefore i PendingAfter wynosiła zero. W A 795 różnych gotowych offsetów i 795 narysowanych, w B 780 i 780. W obu przypadkach ReadyFramesSkipped wynosiło zero. Zliczenia w punktach kontrolnych nie wykluczają chwilowej kolejki pomiędzy próbkami.

### Rozrzut i wolne odpowiedzi

[Założenia](diagnostic-plan.md) · [sześć bloków i lista wolnych próbek](blocks.json) · [odtworzenie](../review/final-blocks.log). P95 z 130 wejść na wariant w obrębie każdego bloku.

| Blok | A ms | B ms | A − B ms |
|---|---:|---:|---:|
| 1 | 39,36 | 41,44 | −2,07 |
| 2 | 41,08 | 37,86 | +3,22 |
| 3 | 41,85 | 39,57 | +2,28 |
| 4 | 43,39 | 40,33 | +3,06 |
| 5 | 42,52 | 40,02 | +2,50 |
| 6 | 48,43 | 41,33 | +7,10 |

W pięciu z sześciu bloków A miało wyższe p95. Wszystkie 10 odpowiedzi powyżej 100 ms spędziło co najmniej połowę tego czasu przed gotowością ramki. W [przebiegu 5, wejście 15](rc06-05-lab/paint.json) upłynęło 604,96 ms do odebrania ramki, 613,48 ms do rysowania i 625,01 ms do [obrazu WGC](rc06-05-lab/frames.csv). To lokalizuje największe opóźnienie przed rysowaniem. [Wcześniejsza diagnostyka](../cpu/rc06-results.md) uzasadnia osobne badanie limitu i czasu odpowiedzi procesu, ale nie rozstrzyga przyczyny tej obserwacji. Zachować ochronę. W następnej próbie obowiązkowo mierzyć skrajne opóźnienia obok p95.
