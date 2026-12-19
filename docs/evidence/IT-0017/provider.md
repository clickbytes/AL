# R07 · zewnętrzny dostawca sesji terminalowej

19 grudnia 2026. Menu rozszerzeń pozwala wybrać deklarację `session-provider` z manifestu, przyznać uprawnienia i otworzyć nową kartę w wybranej domenie. Sesja korzysta ze zwykłego listowania, obserwacji, prawa do pisania i sprzątania należącego do hosta. Zewnętrzny EXE obsługuje wejście i wyjście tej sesji przez ConPTY. Z osobnego uruchomienia służącego poleceniom rozszerzenia korzystają nadal `shared-worker` i `per-session`.

Host sprawdza aktualny manifest, odcisk EXE, rodzaj i identyfikator zadeklarowanej możliwości oraz dokładne przyznane uprawnienia. Adapter Windows uruchamia plik z ustalonymi argumentami `--al-terminal-session <capabilityId>` i katalogiem pakietu. Windows Job stosuje limity z manifestu, zaś przyjęcie do domeny wykorzystuje istniejącą rezerwację sesji. Zmiana limitu CPU może sięgać najwyżej wartości zatwierdzonej dla tego providera.

- Testy hosta Release sprawdziły odmowę przed uruchomieniem, chronioną tożsamość pliku w trakcie startu, przekazanie limitów, anulowanie, zwrot rezerwacji i zamknięcie.
- Bezpośrednia próba ConPTY użyła niezależnie zbudowanego EXE. Potwierdziła poprawne argumenty, katalog roboczy, wejście i zmianę rozmiaru. Przy limicie 175 punktów bazowych, 96 MiB i jednego procesu program demonstracyjny zwrócił znaki Unicode i rozmiar 101×30.
- Testy Desktop Release i test dialogu Avalonia Headless sprawdziły jawny wybór providera, prezentację domeny i utworzenie karty po zatwierdzeniu. Próba dialogu używała kontrolera testowego.

Pierwsza próba paczki wykryła niewłaściwe pole wersji w demonstracyjnym manifeście. Druga ujawniła, że proces obserwowany przez uchwyt z PID może nie zwrócić kodu wyjścia przez właściwość `Process.ExitCode`. Po korekcie próba potwierdza zakończenie procesu oraz zwrot miejsca przez host. Raport diagnostyczny zachowuje błąd pierwotny także przy błędzie sprzątania.

### Opublikowana paczka Windows

Paczka `artifacts/IT-0017-provider-ready` przeszła osiem prób Native AOT bez pomijania. [Próba rozszerzeń](provider/native-aot-extension.txt) potwierdziła odmowę startu bez zgody, zachowanie PID po odłączeniu pierwszego klienta, Unicode i resize, zwrot miejsca po wyjściu oraz sprzątanie po jawnym zamknięciu. Osobny kontrakt wznowienia przez zweryfikowany adapter pozostaje otwarty.

### Powtórzenie prób

~~~powershell
rtk proxy python -B tools/r02/publish.py artifacts/IT-0017-provider-ready --tests
rtk proxy python -B tools/r02/regression.py artifacts/IT-0017-provider-ready "$env:TEMP/AL-regression-IT-0017-provider-ready"
~~~

Kolejny przebieg publikacji i regresji wymaga nowych ścieżek.
