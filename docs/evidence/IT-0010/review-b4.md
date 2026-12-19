# IT-0010 · wydzielony kanał statusu b4

Niezależna próba AOT b4 na Windows. Uruchomiłem równolegle dwa procesy `serve ID --idle-ms 1000`. Po 250 ms wysłałem pierwsze żądanie, potem trzy kolejne co 450 ms od poprzedniej odpowiedzi, wskazując otrzymaną generację. Każdy broker obsługiwał tylko jeden rodzaj żądania. Cztery odpowiedzi zachowały PID i generację w obu próbach. Oba procesy samodzielnie zakończyły się kodem 0.

| Jedyny aktywny kanał | PID | Czas od wyjścia ostatniego klienta do wyjścia brokera |
|---|---:|---:|
| status | 19824 | 1,000 s |
| measure (3 × 4) | 7040 | 1,015 s |

W opublikowanym testaot-b4 powtórzyłem `Partial peers=16 status=ok` i `Saturation outstanding=8 refused=8 status=ok completed=8`. BrokerClient kieruje status na dodatkowy adres. BrokerServer sprawdza operację przed wywołaniem, a zakończenie zależy od bezczynności obu PipeListener i sesji. BrokerPressure potwierdza odmowę pomiaru na kanale statusu bez zmiany wyświetlacza. Przy rozłączeniu test obserwuje teraz zmianę liczby prac 5 → 6 → 5.

Przyjmuję wynik w zakresie [próby](pressure/partial.md). Limit 100 ms dotyczy nawiązania połączenia. Nie zmierzono gwarantowanego czasu odpowiedzi ani dostępności przy zajęciu także czterech połączeń statusu.
