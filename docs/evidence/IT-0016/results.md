# IT-0016 · wykrywanie, zatwierdzenie i GenericCLI

19 grudnia 2026. **Discover command-line tools** pokazuje wyniki skanu PATH i pozwala wskazać plik lokalny. Osobny dialog wyświetla tożsamość pliku i wymaga jawnego zatwierdzenia katalogu oraz tablicy argumentów. Program nie startuje podczas skanu ani podglądu. Po zatwierdzeniu host ponownie sprawdza aktualny plik i pochodzenie. Alias i skrypt pośredni nie kwalifikują się do uruchomienia. Zatwierdzenie obowiązuje tę jedną próbę.

| Próba | Wynik |
|---|---|
| DISC-01 · wykrywanie | PASS dla kontrolowanych PATH/PATHEXT, rejestracji ręcznej, aliasów oraz zmiany zawartości i pochodzenia. Lokalnie wykryto dziesięć kandydatów bez ich wykonania. |
| Desktop Headless | PASS dla wyboru, odmowy dla wrappera, argumentów, katalogu, braku automatycznego startu i odmowy po zmianie pliku. Korzystał z kontrolowanego efektu testowego. |
| Host i adapter Windows | PASS. Niepoprawny komunikat jest odrzucany. Program startuje z jawnym executable/argv i cwd pod ConPTY oraz Job Object. Pinned testy adaptera potwierdziły Git `--version` i lokalnego Pythona z argumentami Unicode i znakami cytowania. |
| Przebieg Native AOT | PASS w izolowanym lab. Nieprawidłowy odcisk nie utworzył sesji ani pliku próby. Zatwierdzony program fixture potwierdził dosłowną tablicę argumentów, katalog, filtrowanie środowiska, limit CPU 5%, wejście i odpowiedź przez PTY oraz sprzątnięcie. [Raport](cli.txt) |
| SESS-05 · rezerwacja próby | PASS z syntetycznym adapterem na Windows w .NET i Native AOT. Dwadzieścia żądań w niezależnych uchwytach SQLite dało jeden start. Ponowne otwarcie bazy zachowało wynik, rezerwację w toku lub blokadę po nieznanym wyniku. Nie zapisywano surowej referencji, identyfikatorów kontekstu ani argumentów. [Testy](../../../tests/Unit/AL.Workspaces.Tests/Program.cs) |

Środowisko GenericCLI przekazuje cztery wartości potrzebne do startu w Windows i nie dziedziczy PATH ani poświadczeń. Ograniczenia Job Object obejmują proces zarządzany. Nie stanowią izolacji uprawnień użytkownika. Przywracanie układu może odzyskać żywą sesję CLI. Gdy sesji brak, nowy start CLI wymaga ponownego jawnego przeglądu.

Pełne SESS-05 pozostaje otwarte. Brakuje zweryfikowanego adaptera dostawcy i uzgodnienia nieznanego wyniku z bieżącym właścicielem. Na tym etapie nie uruchamiano rzeczywistej sesji agenta na koncie użytkownika.


Paczka Windows `artifacts/IT-0016/app` przeszła zamrożoną publikację i siedem prób regresji. [Manifest](app.json) · [Podsumowanie prób](regression/summary.json).

Osobna [próba odzyskiwania okna](window-recovery.txt) potwierdziła Unicode, zmianę rozmiaru, odzyskanie po luce i Ctrl+C. Skrypt izolowanej publikacji otrzymał brakujące referencje oraz jawny wariant AOT blokady zależności.
