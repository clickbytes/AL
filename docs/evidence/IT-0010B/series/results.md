# T5 · porównanie b4 i b5 bez równoległych kompilacji

[Założenia przed próbą](pairs.md) · [Wynik szczegółowy](comparison.json) · [Dane 1](pair-1-b4/series.jsonl) · [2](pair-2-b5/series.jsonl) · [3](pair-3-b5/series.jsonl) · [4](pair-4-b4/series.jsonl)

W kolejności A B B A sprawdziłem 24 generacje właściciela, 24 statusy początkowe i 1320 wywołań roboczych. Wszystkie 1344 poprawne. Każdy właściciel zakończył się naturalnie z kodem 0. Identyfikatory żądań były różne, a PID, czas utworzenia i generacja każdego właściciela spójne. Skróty EXE i zestawów DLL w porównaniu zgodne z [b4](../../IT-0010/run-b4/manifest.json) oraz [b5](../run-b5/manifest.json).

Czasy obejmują tworzenie procesu klienta. P95 liczone metodą najbliższej rangi bez statusów początkowych. Ostatnie kolumny podają największą zmianę pomiędzy końcem pierwszego i piątego okna z sześciu właścicieli danego wariantu.

| Wersja | n | Mediana ms | p95 ms | Maks. ms | Δ uchwytów | Δ commit B |
|---|---:|---:|---:|---:|---:|---:|
| A · b4 managed | 330 | 108,12 | 155,24 | 176,84 | 8 | 1 224 704 |
| B · b5 managed | 330 | 103,80 | 134,39 | 164,31 | 5 | 520 192 |
| A · b4 AOT | 330 | 20,49 | 27,81 | 39,45 | 3 | 1 224 704 |
| B · b5 AOT | 330 | 18,94 | 25,46 | 40,43 | 3 | 700 416 |

Brak założonego sygnału regresji. Wyniki opisują cztery próbki całego scenariusza na tej maszynie. Nie przesądzają o przyczynie zmiany, zachowaniu przy wielogodzinnym obciążeniu ani koszcie kolejnej publikacji z innym kodem. Pierwotne 621 ms dla b4 managed dotyczy [oddzielnej serii](baseline-02.log) podczas innych prac. 

Z katalogu AL odtwórz wszystkie cztery raporty poleceniem `rtk proxy python -B tests/Integration/compare_series.py docs/evidence/IT-0010B/series pair-1-b4 pair-2-b5 pair-3-b5 pair-4-b4`. Każdy plik przechodzi pełne sprawdzenie skryptu zbierającego. Dodatkowo oceniamy wspólne identyfikatory, sesje, zgodność sum i sygnały regresji.
