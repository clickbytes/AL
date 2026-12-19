# IT-0011D L · próba Linux x64

19 grudnia 2026. Lokalny obraz `rust:1-bookworm`, `linux/amd64`, ID `sha256:348bbd81d9ca743b08e1093f830fb4c0460cedbf34e99689bb8f68872a33efd8`, Python 3.11.2. Kontener uruchomiono bez pobierania obrazu, bez sieci i z katalogiem próby zamontowanym wyłącznie do odczytu. Skrypt zwrócił kod 0. [Kod próby](../../../tests/Integration/LinuxPty/probe.py).

| Zakres | Wynik |
|---|---|
| Wybór powłoki konta | `pwd.getpwuid` wskazał `/bin/bash`, ścieżka bezwzględna z `/etc/shells` do wykonywalnego pliku |
| Ścieżka nieprawidłowa | Sprawdzono pustą, względną, zawierającą argumenty, spoza listy oraz brakujący plik. Każda próba użyła zatwierdzonego `/bin/sh`. Brak zatwierdzonego fallbacku zwrócił błąd. |
| UTF-8 | Pełny tekst z polskimi znakami, japońskim zapisem i emoji przeszedł przez PTY dla obu powłok. |
| Rozmiar | `TIOCSWINSZ` dostarczył `SIGWINCH`; proces pierwszoplanowy odczytał 91 kolumn × 37 wierszy. |
| Ctrl+C | Bajt `0x03` przeszedł przez stronę master przy aktywnym `ISIG`. Proces pierwszoplanowy odebrał `SIGINT` i odpowiedział na następną komendę. |
| Zakończenie | Fixture zakończył proces potomny i zebrał jego status. Rodzic potwierdził brak potomka w `/proc`, zebrał kod wyjścia fixture 0 i stwierdził zamknięcie PTY. |

```powershell
$probe = (Resolve-Path tests/Integration/LinuxPty).Path
rtk docker run --rm --pull never --network none --mount "type=bind,source=$probe,target=/probe,readonly" sha256:348bbd81d9ca743b08e1093f830fb4c0460cedbf34e99689bb8f68872a33efd8 python3 -X utf8 /probe/probe.py
```

Dobór bierze ścieżkę powłoki z rekordu konta i sprawdza listę systemową oraz wykonywalność. Do uruchomienia używa `execv` i osobnych argumentów z ustaloną komendą fixture. Obie powłoki weszły w tryb logowania i przekazały proces pierwszoplanowy do fixture przez `exec`. Test dotyczy syntetycznej sesji w jednym obrazie uruchomionym z konta kontenera. Sprzątanie sprawdzono przy planowym wyjściu dla znanego dziecka z fixture. Dowód obejmuje mechanizm POSIX i pozostawia otwarte uruchomienie AL na Linuksie, profile użytkowników, interaktywne zachowanie powłoki i sprzątanie po awarii.
