# R07 · wstrzymanie odczytu workera

Osobny [test odzyskiwania okna](pressure/window-recovery.txt) przeszedł na końcowej paczce.

19 grudnia 2026. Pełny przebieg na paczce Windows Native AOT `artifacts/IT-0017-pressure-final` przeszedł [8 prób z 8](pressure/regression/summary.json). Zachowano inwentarze [app](pressure/app.json), [lab](pressure/lab.json) oraz [źródeł paczki](pressure/inputs.json).

| Próba | Wynik |
| --- | --- |
| Ramka 65 537 bajtów | Host odrzucił żądanie przed przekazaniem workerowi. |
| Ramka 65 536 bajtów, worker po potwierdzeniu przerwał odczyt | Wynik nieznany po 4014 ms. Worker zakończony, stara generacja odrzucona, jawne uruchomienie przydzieliło nową generację. |
| Niezależny klient CMD na tym samym hoście | Odpowiedział 196 ms od początku próby z nieodczytywaną ramką, przed końcem wywołania. Odpowiedział także po sprzątaniu workera. |
| Prywatna pamięć procesu hosta | W badanym przebiegu próbkowany przyrost wyniósł 872 448 bajtów przy progu testu 16 MiB. Pomiar obejmuje jedną oczekującą ramkę i próbki co około 50 ms. |
| Zapis bez oczekiwania na odpowiedź | Przy żywym workerze zapis 64 KiB pozostał w toku przez co najmniej 150 ms. Anulowanie zakończyło go w 6 ms. Dopiero potem test zakończył proces. |

[Raport rozszerzenia](pressure/regression/extension-probe/report.txt) potwierdza zachowanie na opublikowanym hoście. [Osobna próba zapisu](pressure/pipe-write.txt) wywołuje bezpośrednio produkcyjny transport workera i obserwuje wyłącznie operację zapisu. Pomiar pamięci procesu hosta nie obejmuje buforów jądra ani długotrwałego obciążenia wieloma workerami.

Pierwsza paczka przeszła próbę rozszerzenia, a podgląd odnotował timeout renderowania w `CheckWorkspaceAsync`. Końcowa paczka przeszła podgląd i pozostałe próby w jednym przebiegu. Przyczyna pojedynczego timeoutu pozostaje nieustalona. [Pierwszy przebieg](pressure/first/summary.json) · [Błąd podglądu](pressure/first/preview/preview.png.error.txt)

~~~powershell
rtk proxy python -B tools/r02/publish.py artifacts/IT-0017-pressure-final --tests
rtk proxy python -B tools/r02/regression.py artifacts/IT-0017-pressure-final "$env:TEMP/AL-regression-IT-0017-pressure-final"
rtk proxy dotnet run --project tests/Unit/AL.Terminal.Tests -c Release "-p:CorePath=$PWD/artifacts/IT-0017-pressure-final/Devolutions.Terminal.Core.dll" -- extension-pressure artifacts/IT-0017-pressure-final/lab/extensions/fixture/ExternalWorkerFixture.exe
~~~

Kolejny przebieg publikacji i regresji wymaga nowych ścieżek. Późniejszy [przebieg cyklu życia](lifecycle.md) obejmuje również niezgodną wersję protokołu, limit liczby workerów i zasady restartu.
