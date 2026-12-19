# P4 · odczyt na granicy wyjścia

[Plan](idle-edge-plan.md) · [Dane b4](edge-b4.jsonl) · [Dane b6](edge-b6.jsonl) · [Odtwarzanie](../../../../tests/Integration/broker_idle_edge.py)

Obie publikacje zachowały się tak samo w każdej z 30 prób. Wartości w tabeli dotyczą każdej wersji osobno. Trzy osobne generacje na punkt i tryb. Czas od powrotu pierwszego statusu do uruchomienia drugiego procesu klienckiego. Właściciel ma termin bezczynności 1600 ms. Sprawdziłem skróty obrazów i DLL względem obu manifestów.

| Przesunięcie ms | Managed OK / 3 | Native AOT OK / 3 |
|---:|---:|---:|
| 1100 | 3 | 3 |
| 1440 | 3 | 3 |
| 1500 | 3 | 3 |
| 1575 | 0 | 3 |
| 1800 | 0 | 0 |

Pozostałe wyniki drugiego wywołania to w każdej wersji dziewięć odmów owner_unavailable. Trzy z nich na wersję dotyczą procesu, który był żywy przy sprawdzeniu poprzedzającym start klienta managed. W czasie rozruchu klienta właściciel mógł już zakończyć pracę. Nie obserwowano błędów po wysłaniu, przekroczeń czasu ani niezgodnych odpowiedzi. Po zakończeniu właścicieli wszystkie 60 ostatnich odczytów zgłosiło owner_unavailable. Każdy właściciel zakończył się z kodem 0.

Każdy z plików można odtworzyć przez `rtk proxy python -B tests/Integration/broker_idle_edge.py docs/evidence/IT-0010B/transport/edge-b6.jsonl`, zmieniając końcówkę na b4 dla bazy. Przedział od startMs do endMs obejmuje też uruchomienie i zakończenie klienta. Termin po stronie serwera nie jest synchroniczny z tym zegarem. Wynik nie wyklucza bardzo wąskiego wyścigu przy przejściu do zamykania ani nie przesądza o wyniku zapisu po utracie połączenia.
