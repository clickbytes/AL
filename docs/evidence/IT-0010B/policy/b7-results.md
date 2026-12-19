# IPC-02 · b7 po wydzieleniu wymiany

W porównaniu manifestów [b6](../run-b6/manifest.json) i [b7](../run-b7/manifest.json) zmieniły się dwa wejścia runtime. BrokerServer zachowuje uwierzytelnianie za pomocą systemowego uchwytu, wybór adresu i sprzątanie. BrokerExchange odpowiada za czas wymiany, sprawdzanie wiadomości, wysłanie do sesji i obserwację rozłączenia. Pobranie tożsamości przez funkcję przekazaną przez serwer następuje w obrębie tego samego terminu co wcześniej. Klient nie wybiera tej funkcji.

| Warunek | Obserwacja | Zakres |
|---|---|---|
| Inny obraz, brak właściciela, stara generacja, wersja, nadmiar danych, nieoczekiwane pole | [Po sześć odmów i poprawne użycie każdej publikacji](../peers-b7.log) | Zwykły CLI po obu stronach. Dwa ostatnie błędy są sprawdzane już na wejściu CLI. |
| Źródło i identyfikator procesu, wersja, generacja i prawo | [Cztery skorelowane odpowiedzi odmowne](../../../../tests/Unit/AL.Runtime.Tests/ExchangeValidation.cs), bez wyniku ani zmiany modułu | Ramki w pamięci, tożsamość wystawiona przez test, produkcyjne Wire, BrokerExchange i BrokerSession |
| Pomiar na adresie statusu, błędny JSON, rozmiar 0 i 4097 | Brak odpowiedzi oraz brak skutku. Po każdym przypadku status i następny pomiar prawidłowe | Strumień pamięciowy. Dodatkowo adres statusu sprawdzony przez istniejący test Windows. |
| Poprawny spowolniony odczyt | 750 ms przed pierwszym odczytem i fragmenty do 7 bajtów, prawidłowy wynik | Strumień pamięciowy |
| Odebranie i przywrócenie prawa po przyjęciu | Oczekująca operacja nie wykonała się, efekty 1 i 4 | Prawdziwy potok i bariera w procesie testowym |
| Inna tożsamość procesu i reconnect | Cztery odmowy, stany 2, 4, 7 i 8, usunięcie wpisu po wyjściu klienta | Oddzielny proces potomny i nowe połączenie dla każdej operacji |
| Zmiana praw na publikacji | [24 zgody, 36 odmów i dwie odmowy startu bez właściwego potoku](b7.log) | [Osiem generacji](b7.jsonl), ten sam scenariusz co [b6](b6-results.md) |

[Log managed](../build/b7-unit.log) · [Log AOT](../build/testaot-b7.log) · [Weryfikacja publikacji](../../../../tools/r01/verify_policy.py). Warstwy są rozdzielone. Nie wysyłano sfabrykowanej tożsamości klientem produkcyjnym. Test nie daje gwarancji integralności bibliotek na dysku ani kontroli uprawnień do przyszłych sesji terminala.
