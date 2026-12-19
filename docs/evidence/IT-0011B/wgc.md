# IT-0011B B4 · diagnostyka geometrii WGC

19 grudnia 2026. Przy identycznym archiwalnym rejestratorze RC06 dostarczył 65/65 znaczników, a B4 zwrócił `marker_sequence`. W 1776 klatkach B4 wszystkie identyfikatory miały wartość −1. Obie próby raportowały `CpuRate=500`, czyli ochronę 5% CPU. SHA-256 archiwalnego rejestratora wynosi `c75bf8cc7c35cb004a9fe65b1dc6322e98ed1895020e8a8921aa5513e7905aa1`.

`PerformanceProbe` otwiera okno diagnostyczne. `PaintObservation` sprawdza trzeci rząd, a `TerminalFixture` umieszcza kolor na początku rzędu i kod znacznika od jego siedemnastej kolumny. B4 domyślnie ukrywa panel sesji, usuwa poprzedni margines panelu i przenosi akcje do niższego paska. Stary początek wycinka był związany z układem RC06. [Kod rejestratora](../../../tests/Integration/FrameWitness/Capture.h) · [Próba rysowania](../../../src/AL.Desktop/PerformanceProbe.cs) · [Układ B4](../../../src/AL.Desktop/TerminalWindow.Layout.cs).

## Jedna próba z przesuniętym wycinkiem

W kopii `FrameWitness` w `%TEMP%\AL-B4-WGC-rx2j3umc\crop-src` zmieniono wyłącznie `left` z `218 * scale` na `16 * scale` oraz człon `top` z `166 * scale` na `78 * scale`. Zachowano korektę `max(0, size.Height - client.bottom - 12)`, szerokość `334 * scale`, wysokość `54 * scale` i dekoder. `scale` pozostaje `GetDpiForWindow(hwnd) / 96.0`, a rejestrator nadal dopuszcza wyłącznie HWND swojego procesu potomnego. Zbudowano tę kopię standardowym skryptem z MSVC x64 (`/std:c++20 /utf-8 /O2 /EHsc /W4 /MT`, Visual Studio Developer PowerShell 18.11.3). SHA-256 nowego rejestratora wynosi `a40866fade2bcdc5361b1437f53d457f543bd01df6d0365764cf7d7dd9fa9f5a`.

```powershell
rtk proxy pwsh -NoProfile -File "$root/crop-src/build.ps1" -Out "$root/crop-build"
rtk proxy python -B tools/r02/compositor.py artifacts/IT-0011B/lab "$root/crop-build/FrameWitness.exe" "$root/b4-crop"
```

| Przebieg | Znaczniki | Klatki | Gotowy obraz WGC ms, mediana / p95 / max |
|---|---:|---:|---:|
| RC06, archiwalny wycinek | 65/65 | 1774 | 33,2964 / 36,3589 / 41,7403 |
| B4, archiwalny wycinek | 0/65 | 1776 | brak wyniku |
| B4, przesunięty wycinek | 65/65 | 1774 | 37,6296 / 43,8013 / 49,1784 |

Przesunięty wycinek odzyskał wszystkie znaczniki w kolejności i dał kod wyjścia 0. `CpuRate=500`; zgłoszono 65 gotowych i 65 narysowanych ramek, zero pominiętych. Ślady `frames.csv`, `paint.json`, `images.json` i podsumowania udanych prób znajdują się w `%TEMP%\AL-B4-WGC-rx2j3umc` w osobnych katalogach `rc06`, `b4` i `b4-crop`.

Wynik potwierdza błąd geometrii rejestratora dla badanego układu. Jedna próba z inną geometrią wycinka nie rozstrzyga regresji opóźnień ani skrajnych opóźnień z serii RC06. Do docelowej poprawki testu wyznaczyć pozycję trzeciego rzędu z przeliczenia współrzędnych `TerminalView` na klienta okna diagnostycznego, przekazać ją rejestratorowi przez kanał próby i uwzględnić DPI oraz przesunięcie ramki WGC. Zachować weryfikację właściciela HWND i wąski wycinek. Pełne porównanie WGC i macierz DPI pozostają OPEN.

[Podsumowanie poprawionego odczytu](perf/wgc-adjusted-crop/summary.json) · [Klatki](perf/wgc-adjusted-crop/frames.csv).
