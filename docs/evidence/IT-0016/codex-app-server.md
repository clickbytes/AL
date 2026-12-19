# R06 · próba lokalnego Codex App Server

19 grudnia 2026. Lokalny natywny `codex.exe` z pakietu npm zgłosił `codex-cli 0.178.0`. Program miał 400 628 016 bajtów i SHA-256 `6eec5fe53d543a96e588e4c21810824b31154770dea9dac1ad2c1d9c8a177c42`. Polecenia pomocy potwierdziły obsługę `app-server --listen stdio://` i generowania schematu zgodnego z wersją instalacji.

Próba użyła efemerycznego profilu, osobnych katalogów oraz środowiska bez odziedziczonych poświadczeń. Wymiana `initialize`, `initialized`, `account/read` z `refreshToken=false` zakończyła się poprawnie. Serwer zgłosił Windows i wersję 0.178.0. Odpowiedź miała `account=null` i `requiresOpenaiAuth=true`. Kod wyjścia wyniósł 0. Zakres próby obejmował negocjację i odczyt stanu konta.

Dokumentacja rozdziela `thread/resume` i `turn/start`. Pierwsza operacja może zwrócić metadane żądanej rozmowy bez przesyłania historii. Sam odczyt rozmowy albo listy wczytanych rozmów nie potwierdza konkretnej próby AL. Dokumentacja używa ID JSON-RPC do korelacji żądania z odpowiedzią i nie opisuje dla wznowienia klucza idempotencji. [Kontrakt Codex App Server](https://learn.chatgpt.com/docs/app-server)

## Punkt integracji

Właściciel AL ma wiązać lokalny, zatwierdzony plik i wersję adaptera z profilem, katalogiem projektu, domeną oraz wiarygodną tożsamością konta. Odpowiedź z odizolowanego kanału potwierdza stan konta; pole konta dostarczone przez klienta AL nie stanowi dowodu. Przed wysłaniem wznowienia właściciel wiąże token rezerwacji i dokładne żądanie z potwierdzeniem `Unknown`. Odpowiedź z tego samego kanału musi pasować do ID żądania i identyfikatora rozmowy. Dopiero wtedy powstaje nowa generacja AL. Utrata odpowiedzi pozostawia stan `Unknown` do uzgodnienia.

Kolejny krok obejmuje ograniczony launcher z ustalonymi argumentami i kontrolowanym `CODEX_HOME`, walidację odpowiedzi na testowym kanale oraz powiązanie stanu konta z zaufanym profilem. Weryfikacja rzeczywistego wznowienia wymaga oddzielnej rozmowy testowej w odpowiednim profilu bez uruchamiania tury.
