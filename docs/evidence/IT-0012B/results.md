# IT-0012B · AL Shell i prawdziwe TUI

19 grudnia 2026 · S1–S3 w zakresie lokalnego routingu Windows. [Raport Native AOT](vim.txt).

Próba z Git for Windows Vim 9.2 działała przez CMD, rzeczywiste ConPTY i osobny plik tymczasowy. Vim startował z `-N -u NONE -i NONE -n` i zmienną TERM ustawioną w izolowanym CMD. Weryfikacja opierała się na treści bufora i znaczniku powrotu do CMD, ponieważ ten Vim rysował bez zmiany pola Alternate.

- Zdarzenia TextInput i KeyDown trafiły do Vima. Pole Commands analizowało błędny tekst bez przekazania go do powłoki. Próba wysłania tekstu do terminala przy otwartym panelu nie zmieniła bufora.
- Drugi klient przejął zapis po przygotowaniu End session. Execute odrzuciło operację starego klienta. Escape przywrócił fokus, a obserwator nadal nie mógł pisać.
- Po odzyskaniu sterowania klawisz Tab i `:wq` zapisały dokładnie `alpha<TAB>beta`. Powrócił znacznik CMD. Oddzielny smoke Ctrl+C przez ConPTY oraz wcześniejsza routowana próba Ctrl+C na fixture przeszły.

Uruchom `AL.Desktop.exe --vim-probe <nowy-raport.txt>` z `artifacts/IT-0013/lab`. Próba zakłada lokalne Git for Windows w standardowym katalogu i startuje własną instancję hosta. Panel jest lokalną częścią AL Shell. Polecenia ALC nie uruchamiają dowolnego procesu. Native prowadzi powłokę i jej TUI. Szersze próby CLI i natywnych zdarzeń IME pozostają otwarte.
