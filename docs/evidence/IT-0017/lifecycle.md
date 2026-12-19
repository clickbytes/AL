# R07 · zgodność i cykl życia workera

19 grudnia 2026. Końcowa paczka Windows Native AOT `artifacts/IT-0017-lifecycle-final` przeszła [8 z 8 prób](lifecycle/regression/summary.json). Zachowano inwentarze [app](lifecycle/app.json), [lab](lifecycle/lab.json) i [źródeł paczki](lifecycle/inputs.json).

Lab zawiera dwa osobno skompilowane EXE. Pakiety mają taki sam manifest z protokołem 1, a odmiana niezgodna odpowiada komunikatem `HelloAck` w wersji 2 i czeka na zakończenie przez właściciela. Żaden fixture nie wchodzi do paczki użytkowej.

- [Przebieg niezgodności](lifecycle/handshake/extension-probe/report.txt) potwierdził pięć kolejnych odmów, brak procesu po każdej z nich oraz start zgodnego workera po serii odmów. Osobna próba potwierdza, że niezgodny EXE faktycznie wysyła wersję 2 i sam pozostaje uruchomiony.
- Po nieoczekiwanym wyjściu albo przekroczeniu terminu wywołania host zwalnia proces i odrzuca zbyt wczesny jawny start. Odstępy w obrębie klienta wynoszą 250 ms, 500 ms, 1 s i maksymalnie 2 s. Wykrycie awarii po co najmniej 30 sekundach aktywności zaczyna nową serię. Poprawny drain i rozłączenie czyszczą stan. Wcześniejszej operacji host nie ponawia.
- [Końcowa próba](lifecycle/regression/extension-probe/report.txt) potwierdziła 30 odmów startu w okresie oczekiwania, odzyskanie wyłącznie na żądanie oraz nowe generacje. Czterej niezależni klienci uruchomili po jednym workerze. Piąty dostał odmowę, a rozłączenie jednego klienta zakończyło jego proces i zwolniło miejsce. Drugi worker wciąż odpowiadał.
- Test jednostkowy hosta z kontrolowanym zegarem potwierdził dokładne progi, reset, izolację klienta oraz zachowanie po odmowie przyznania uprawnień lub niezgodnym odcisku.

Nadal pozostają dwa umiejscowienia z oddzielnym providerem sesji, pomiar limitów zasobów pod równoległym obciążeniem oraz negocjowanie kontraktów rzeczywistego wznowienia. [Punkt wznowienia](../../plans/IT-0017-R07.md)
