# IT-0011B B4 · próba wydajności Native AOT

19 grudnia 2026. Windows 10 x64 19044, 16 procesorów logicznych. Badano `artifacts/IT-0011B/lab`, zbudowany z lokalnymi zmianami B4 na bazie `b89d6784c4df10c170dab2042596da2d8b0b002f`. Inwentarz `app` zgadza się z manifestem dla 18/18 plików. W `lab` pliki aplikacji mają te same skróty z wyjątkiem katalogu obrazów `session.images` przygotowanego dla pakietu testowego. SHA-256 badanego `AL.Desktop.exe` to `cf7bd1af34d2acac1cbfe5ea38cf83c0496493b935e0c2bea113f6c4f709b7f4`, a `AL.SessionHost.exe` to `7cfcb6aeb3e3c3bab323bb105df9ef1713aa81a8aed45a5c12783ae7aa8b17a3`.

## Gotowość CMD

| Seria | Próby | Gotowość ms, mediana / maksimum | Prywatna pamięć okna po gotowości MiB, mediana / maksimum |
|---|---:|---:|---:|
| B0 RC06 cold-process | 3 | 303,32 / 312,68 | 95,23 / 95,40 |
| B0 IT-0011C cold-process | 3 | 262,26 / 290,24 | 93,36 / 94,72 |
| B4 cold-process | 3 | 258,35 / 326,60 | 94,20 / 94,95 |
| B4 warm | 3 | 273,49 / 288,03 | 94,13 / 96,50 |

Czasy gotowości w kolejności startów wyniosły 326,5966, 258,3545 i 251,8034 ms w trybie cold-process oraz 271,2763, 288,0323 i 273,4908 ms w warm. Wszystkie uruchomienia B4 zakończyły się poprawnie. Pomiar obejmuje czas tuż sprzed uruchomienia procesu do narysowania promptu CMD z prawem pisania. Każda próba cold-process miała odrębnego właściciela, a seria warm korzystała z jednego właściciela przygotowanego osobnym startem. Odczyty pamięci i liczników GPU były dostępne dla wszystkich sześciu prób. P95 metodą najbliższej rangi pokrywa się z maksimum przy trzech próbach. [Pomiar B0](baseline.md).

Wszystkie sześć startów B4 zmieściło się w 500 ms. Maksimum krótkiej serii cold-process było o 13,91 ms wyższe od maksimum RC06 z B0. Serie odbyły się o różnych porach i bez losowania kolejności. Program zachowywał cache systemu. Dane służą do kontroli działania i nie rozstrzygają wpływu zmian B4 na rozkład czasu startu. Archiwalna seria RC06 miała po 20 startów cold-process i warm. [Wyniki RC06](../IT-0011/perf/results.md).

## Pamięć po stabilizacji

Skrypt `idle.py` zwrócił kod 0. Po co najmniej 30 s stabilizacji zebrał 81 odczytów w 80 s z jednego okna z CMD. Odczyty GPU były dostępne w 9/9 prób.

| Pomiar | RC06 mediana / p95 / max | B4 mediana / p95 / max |
|---|---:|---:|
| Prywatna pamięć okna, MiB | 96,52 / 97,90 / 98,09 | 98,32 / 99,70 / 100,14 |
| RSS okna, MiB | 74,64 / 76,00 / 76,15 | 75,91 / 77,40 / 77,82 |
| Prywatna pamięć całej sesji, MiB | 107,87 / 110,14 / 110,40 | 109,95 / 112,34 / 112,92 |

Cel PERF-02 wynoszący 100 MiB prywatnej pamięci okna został przekroczony w 2 z 81 odczytów B4 (100,0781 i 100,1406 MiB). Maksimum wzrosło o około 2,05 MiB względem archiwalnego RC06. Jedna sesja na wersję przy pomiarach o różnych porach nie pozwala przypisać wzrostu zmianom UI. Do pełnego porównania potrzebne są powtarzane pomiary obu wersji. [Archiwalny PERF-02](../IT-0011/perf/results.md#perf-02--jedno-okno-i-cmd).

[Surowe odczyty bezczynności](perf/idle/memory.jsonl) · [Próbki cold](perf/cold/samples.jsonl) · [Próbki warm](perf/warm/samples.jsonl)

## Odtworzenie

Pliki surowe, raporty i skróty badanych EXE znajdują się w `%TEMP%\AL-B4-bc868576-36dd-4bb2-9430-e2e0e9368bce`. Poniższe polecenia wymagają nowego `$out` i dwóch podkatalogów startowych uruchamianych kolejno. Każda próba startowa zwróciła kod 0.

```powershell
rtk proxy python -B tools/r02/startup.py artifacts/IT-0011B/lab "$out/cold" cold-process --count 3
rtk proxy python -B tools/r02/startup.py artifacts/IT-0011B/lab "$out/warm" warm --count 3
rtk proxy python -B tools/r02/idle.py artifacts/IT-0011B/lab "$out/idle"
```

Pełne porównanie WGC, start w świeżym profilu Sandbox i macierz DPI pozostają OPEN. [Protokół RC06](../IT-0011/perf/plan.md).


## Porównanie pamięci

W próbie B4 pierwszy odczyt po rozgrzaniu to 96,78 MiB, a w archiwalnym przebiegu RC06 95,04 MiB. Od pierwszej próbki do próbki 78 przyrost wyniósł odpowiednio 2,98 MiB i 2,92 MiB. Wynik pokazuje różnicę już na początku i podobny przyrost w obu przebiegach. Porównanie dwóch serii wykonanych w różnych warunkach nie pozwala przypisać przyczyny. Następna próba powinna przeplatać zamrożone paczki z tym samym DPI, obciążeniem i ustawieniami próby. Jeśli różnica się powtórzy, w kopii diagnostycznej B4 wyrównać obszar w pikselach i rozmiar PTY do RC06, zachowując pozostałe zmiany.

## WGC z archiwalnym obszarem odczytu

Wykonano po jednym przebiegu z ochroną 5% CPU. RC06 zaliczył 65 znaczników w 1774 klatkach. Mediana 33,30 ms, p95 36,36 ms, maksimum 41,74 ms. B4 nagrał 1776 klatek i w stałym obszarze rozpoznał zero znaczników. Odrzucony przebieg `marker_sequence` nie dostarcza wyniku opóźnienia B4. Nowy układ zmienił pozycję terminala względem okna. [Ślad RC06](perf/wgc-fixed-crop/rc06/summary.json) · [Odrzucony ślad B4](perf/wgc-fixed-crop/b4/frames.csv).

Po przesunięciu wycinka diagnostycznego B4 rozpoznano 65 z 65 znaczników przy ochronie 5% CPU. Mediana 37,63 ms, p95 43,80 ms, maksimum 49,18 ms. [Procedura i ograniczenia](wgc.md).
