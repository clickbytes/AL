# IT-0010B · P2–P3 · Wersja nadania i praca w kolejce

Właściciel P. Podstawa próby to [granica zaufania i odczyt b4](trust.md). Środowisko Windows x64, SDK .NET 10.0.403, ModuleApps 0.3.0 na `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`. Do izolowanego katalogu skopiowano `src` i projekt testów bez `bin` i `obj`. Tymczasowy Program.cs wywołuje wyłącznie `AuthorizationChecks.Run`.

| Próba | Oczekiwanie i wynik |
|---|---|
| Wstrzymany pierwszy handler i przyjęta druga praca | Cofnięcie między przyjęciem i startem dopuszcza zakończenie pierwszej, zwraca `access_denied` dla drugiej, efekty wynoszą `[1]`. Zaliczone. |
| Powtórzenie bootstrapu tej samej tożsamości | Znacznik cofnięcia pozostaje. Obie operacje odrzucone. Zaliczone. |
| Jawne ponowne nadanie jednego prawa | Nowy pomiar działa, status i stara wersja pomiaru odrzucone. Test kolejki wykazał końcowe efekty `[1, 3]`. Zaliczone. |
| Nowa instancja z tym samym PID, obce nadanie i inna generacja | Niezależna tożsamość bez nadania odrzucona. Nadanie obcego wystawcy i inna oczekiwana generacja dają `stale_generation`. Zaliczone. |
| Pełny rejestr | Nowy wpis odrzucony. Po usunięciu tożsamości przez zaufane ForgetExited można nadać dostęp nowej instancji bez przywrócenia starej wersji. Zaliczone. |

```powershell
rtk proxy dotnet run --project tests/Unit/AL.Runtime.Tests -p:ModuleAppsRoot=$modules
rtk proxy dotnet publish tests/Unit/AL.Runtime.Tests -r win-x64 -c Release -p:PublishAot=true -p:ModuleAppsRoot=$modules -o .policy-aot
rtk proxy .\.policy-aot\AL.Runtime.Tests.exe
```

Wszystkie trzy komendy zwróciły kod 0. Oba uruchomienia wypisały `PASS authorization generation, queued revocation, reconnect and explicit regrant`.

| Plik | SHA-256 |
|---|---|
| BrokerAuthorization.cs | `97cc9e89fa94f56f631baad3ed0dccde095984b937df46523dfb69fb2049da14` |
| PeerPermissions.cs | `ac6b49dd9d449802c021ecb7726a498ba8345493b8faf3c9465847456de72376` |
| AuthorizationChecks.cs | `dded5093756f5f954d2172ff1ab38cac42b53be92e6eb783409c9957c6b76966` |
| Testowy EXE Native AOT | `b5c1414c17e0abd2fe19e9e1d4cd4dd9d0efec91d2e1c71c0185096eaa0b859b` |

Próby działają na rzeczywistym dyspozytorze LocalClient z syntetyczną tożsamością. Stan modułu mierzy lista efektów testowego handlera. Broker i endpoint wymagają niezależnej próby integracyjnej, w tym fałszywego źródła w JSON i ponownego połączenia przez pipe. Odmowa przeciążonego rejestru jest częścią polityki. Do odzyskiwania miejsca integracja może użyć ForgetExited po potwierdzeniu końca konkretnej instancji procesu. Recenzja P3 pozostaje otwarta.
