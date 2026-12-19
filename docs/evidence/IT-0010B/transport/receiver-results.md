# T2 i T5 · powrót po pauzie odbiornika

[Metoda](receiver-plan.md) · [Plan odtworzenia b4](baseline-receiver-plan.md) · [Recenzja b8](../review/transport-b8.md) · [Weryfikator](../../../../tools/r01/verify_receiver.py)

We wszystkich czterech wariantach prowadzimy po trzy generacje, w każdej pięć cykli. Najpierw zajęte są miejsca pomiarów, potem wszystkie miejsca obu adresów. W każdym cyklu wracają dwa poprawne wywołania po **każdej** grupie. W każdym wierszu jest 15 udanych prób kontroli przy 16 pomiarach oraz 15 prób przy 16 + 4 z wynikiem podanym w tabeli. Pole controls w pliku podsumowania oznacza 60 prawidłowych odpowiedzi po ustąpieniu pauzy, z różnymi ID, jedną parą na powrót.

| Źródła testowanego klienta i nasłuchu | 16 + 4 | Powroty | Min / mediana / maks. ms | Zakres uchwytów |
|---|---|---:|---|---|
| [b4 managed](b4-receiver-managed.log) | owner_unavailable | 30 | 4187 / 4242 / 4321 | 283–292 |
| [b4 AOT](b4-receiver-aot.log) | owner_unavailable | 30 | 4242 / 4283,5 / 4356 | 169–170 |
| [b8 managed](b8-receiver-managed.log) | owner_busy | 30 | 4185 / 4243 / 4309 | 282–297 |
| [b8 AOT](b8-receiver-aot.log) | owner_busy | 30 | 4234 / 4282,5 / 4321 | 166–169 |

Czas do zakończenia obu odpowiedzi kontrolnych, od startu danej grupy. Po 540 prawidłowych żądań w każdym wierszu odczytano do bufora odbiornika testowego. Po stronie odbiornika dostarczenie reszty danych do czytnika zostało wstrzymane po pierwszym bajcie. Wszystkie 540 osiągnęło termin i zakończyło się bez efektu i bez odpowiedzi. Każde następne wywołanie kontrolne użyło pierwotnej generacji. Ciągłość pracy właściciela potwierdzają PID, czas utworzenia i generacja. Różnice czasów nie uzasadniają twierdzenia o przyspieszeniu. [Porównanie b4](receiver-b4.json) i [b8](receiver-b8.json) obejmuje także private commit całego procesu testowego z klientami.

Do b4 użyto [adaptera testowego](../../../../tools/r01/prepare_receiver_baseline.py) z [zarejestrowanymi skrótami](b4-adapter.json). Oryginalny plik BrokerServer ma prywatną metodę obsługi połączenia, więc identyczny fragment czytania i wywołania skopiowano do projektu testowego z parametrem Stream. Kod b4 nie ma osobnych nadań, klient i PipeListener pochodzą z archiwum. Kompilacje testów są odrębne od wydanych plików CLI. Zajętość w tej próbie wywołuje adapter odbiornika jedynie w testach. Wszystkie połączenia systemowe przesyłają kompletne żądania. Dla braku bajtów w samym potoku mamy pojedynczą regresję na kompilację. Pierwotna macierz powtarzanych niepełnych transmisji pozostaje OPEN.

~~~powershell
$dir = "docs/evidence/IT-0010B/transport"
rtk proxy python -B tools/r01/verify_receiver.py --b4 "$dir/b4-receiver-managed.log" "$dir/b4-receiver-aot.log"
rtk proxy python -B tools/r01/verify_receiver.py "$dir/b8-receiver-managed.log" "$dir/b8-receiver-aot.log"
~~~
