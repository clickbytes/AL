# IT-0008C/AL — czy odmowa pochodzi od limitu grupy?

**W sześciu z sześciu odmów Windows zgłosił próbę przekroczenia limitu właściwej grupy przez właściwego potomka.** W obu kontrolach z obciążeniem 192 MiB nie było odmowy ani powiadomienia o przekroczeniu. Zmniejszenie JobMemoryLimit o 64 MiB zmniejszyło liczbę zaakceptowanych bloków po 8 MiB z 44 do 36 w każdej z trzech par. [Przewidywania](plan.md) dotyczące alokacji i powiadomień potwierdziły się. **GOV-03 pozostaje FAIL** dla pierwotnego progu PeakJobMemoryUsed.

## Dowody

Seria [events-01](events-01/manifest.json) rozpoczęła się 2026-12-18 o 14:27:04 UTC. Każdy przebieg miał własny Job Object i odrębny port bez przypisanych plików. Powiązanie ustawiono przed przypisaniem PowerShell. We wszystkich ośmiu próbach port przed obciążeniem zgłosił oba procesy przez NEW_PROCESS (6). Każdy pakiet miał klucz przypisany do grupy, a każdy przebieg inny klucz. Poniżej podano PID obserwowanego potomka, a dla prób z odmową także numer żądania, którego okno odbioru zawierało JOB_OBJECT_MSG_JOB_MEMORY_LIMIT (10).

| Przebieg | Limit MiB | Klucz portu | PID potomka | Sukcesy | Odmowa i kod 10 | Szczyt grupy (B) |
|---|---:|---:|---:|---:|---|---:|
| [01 kontrola](events-01/01-384-control.json) | 384 | 694067743 | 15832 | 24 | brak | 227 135 488 |
| [02 A](events-01/02-384-limit.json) | 384 | 541440507 | 11416 | 44 | próba 45 | 403 795 968 |
| [03 B](events-01/03-320-limit.json) | 320 | 55431220 | 22212 | 36 | próba 37 | 336 154 624 |
| [04 B](events-01/04-320-limit.json) | 320 | 1781199654 | 4460 | 36 | próba 37 | 335 769 600 |
| [05 A](events-01/05-384-limit.json) | 384 | 987512037 | 23516 | 44 | próba 45 | 403 206 144 |
| [06 A](events-01/06-384-limit.json) | 384 | 290297869 | 2768 | 44 | próba 45 | 403 505 152 |
| [07 B](events-01/07-320-limit.json) | 320 | 480472835 | 17204 | 36 | próba 37 | 336 216 064 |
| [08 kontrola](events-01/08-320-control.json) | 320 | 804336082 | 21856 | 24 | brak | 226 775 040 |

W każdej próbie z odmową pobrano dokładnie jeden pakiet 10 w fazie `response`, po odczytaniu odpowiedzi za dany krok i przed wyrażeniem zgody na zwolnienie. Nie było kolejnych w dodatkowym oknie 250 ms ani w pozostałych odczytach. W kontrolach port też był aktywny. Zarejestrowano po dwa pakiety NEW_PROCESS oraz końcowy ACTIVE_PROCESS_ZERO (4). Nie zakładano, że dla każdego wyjścia pojawi się osobny pakiet EXIT_PROCESS.

Przykład z [02 A](events-01/02-384-limit.json). Po 44. sukcesie w zakresie potomka pozostawało 352 MiB MEM_COMMIT i 64 MiB MEM_RESERVE. Ostatnie żądanie wysłano w 1 149 572 µs od uruchomienia zegara portu. Odpowiedź o odmowie VirtualAlloc z kodem 1455 odczytano w 1 165 480 µs. Pakiet 10 pobrano w 1 165 519 µs z kluczem 541440507 i PID 11416. Okno zamknięto w 1 427 709 µs. Stan całego żądanego bloku 8 MiB według VirtualQuery to MEM_RESERVE przed i po odmowie. PrivateUsage PowerShell pozostało na poziomie 20 066 304 B, potomka 375 341 056 B. Szczyt wzrósł z 395 407 360 do 403 795 968 B. Odczyty wykonano na utrzymywanych uchwytach. Kolejność odczytów nie wyznacza kolejności zdarzeń w jądrze.

## Przyjęte zobowiązania i szczyt

W sześciu próbach po odmowie liczba stron MEM_COMMIT i MEM_RESERVE nie zmieniła się. Przy limicie 384 MiB wszystkie trzy sesje utrzymały 352 MiB przyznanych w badanym zakresie. Przy 320 MiB utrzymały 288 MiB, pozostałe 128 MiB miało stan MEM_RESERVE. W każdym przypadku stan badanego bloku przed i po odmowie to R → R. Udane przydziały miały R → C. Podane bajty dotyczą zakresu testowego, poza nim oba procesy mają dodatkowe zobowiązania.

| Próba | Suma PrivateUsage po ostatnim sukcesie i po odmowie (B) | Zapas do limitu (B) | Szczyt ponad limit (B) |
|---|---:|---:|---:|
| 02 A | 395 407 360 | 7 245 824 | 1 142 784 |
| 03 B | 327 766 016 | 7 778 304 | 610 304 |
| 04 B | 327 380 992 | 8 163 328 | 225 280 |
| 05 A | 394 817 536 | 7 835 648 | 552 960 |
| 06 A | 395 116 544 | 7 536 640 | 851 968 |
| 07 B | 327 827 456 | 7 716 864 | 671 744 |

[Przeliczenie](events-01/summary.json) potwierdziło przyrost szczytu o 8 388 608 B w każdej odmowie, jak w [wariancie B z IT-0008B](../../IT-0008B/memory/results.md). Na ostatnim udanym kroku suma PrivateUsage zwiększyła się o 8 404 992 B. Przy odmowie nie zmienił się żaden z dwóch składników. Zapas był za każdym razem dodatni i mniejszy od wielkości żądania. Dwie kontrole bez odmowy miały szczyty poniżej ustawionych limitów.

## Reakcja, kontrola i sprzątanie

W ośmiu sesjach VirtualFree zwolniło cały zarezerwowany zakres. VirtualQuery potwierdziło 416 MiB MEM_FREE, a spadek sumy PrivateUsage był zgodny z przyjętymi blokami w tolerancji 2 MiB. Ten sam potomek odpowiedział na nowe wejście przez ConPTY znacznikiem `EV-RECOVERED-z`. Na każdej granicy operacji właściciel odczytywał stan dwóch żywych procesów w swojej grupie. Porównano pierwotne uchwyty i czasy utworzenia przed i po pracy. TerminateJobObject zakończyło procesy kodami 79 i 79. W każdej próbie grupa miała po zakończeniu zero aktywnych procesów według odrębnego odczytu QueryInformationJobObject. Osiem kodów 0 programu pomiarowego potwierdza zebranie danych i sprzątanie.

Badano jeden host Windows 10.0.19044.6937 x64, 16 procesorów logicznych, strony 4096 B, .NET 10.0.14 i PowerShell 7.6.6. Przed każdym startem dostępne było ponad 111 mld bajtów pamięci fizycznej. PowerShell należał już do innego job. Nie zmieniano polityki nadrzędnej. Na własnej grupie odczytano przed wznowieniem i po pracy ten sam limit commit, twardy limit CPU 5%, kill-on-close i maksymalnie dwa procesy.

## Co ten wynik wnosi do oceny GOV-03

Microsoft opisuje [odmowę przy przekroczeniu twardego limitu zobowiązań grupy](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information). [Znaczenie pakietu 10](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_associate_completion_port) wiąże go z procesem próbującym przekroczyć limit grupy. Połączenie tego pakietu z właściwym kluczem, PID, żywym uchwytem, odmową i brakiem nowych stron stanowi dodatkowy dowód działania limitu na tym hoście. Wzmocnieniem są kontrole bez odmowy i przewidywalne przesunięcie progu o osiem bloków. Sam błąd 1455 nie rozróżnia przyczyn odmowy.

Pakiet nie ma identyfikatora żądania ani czasu jego wykonania. Łączymy go z próbą przez wyłączny port, kontrolę PID i jedno żądanie na okno między potwierdzeniami. Nie wyklucza to opóźnionego pakietu ani innych wewnętrznych alokacji potomka. [Dostarczenie nie jest gwarantowane](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects). Dlatego brak pakietu powinien pozostawiać kwestię przypisania nierozstrzygniętą. Nie należy uzależniać zatrzymania albo bezpieczeństwa procesu od otrzymania tej wiadomości.

**Rekomendacja do dalszej oceny.** Zachować osobną ocenę zachowania twardego limitu i osobne raportowanie historycznego szczytu. Do oceny zachowania przydatny jest zestaw obserwacji obejmujący odmowę, stan docelowego bloku i całego zakresu, zmianę zobowiązań procesów, przesunięcie progu, reakcję i sprzątanie. Zdarzenie portu wzmacnia przypisanie przyczyny. Nie przesądza, co działo się wewnątrz wywołania. Nie modyfikujemy progu ani nie odejmujemy wielkości odmowy od szczytu. Następne pytanie dotyczy powtarzalności na drugim obrazie Windows z inną polityką nadrzędną.

## Sprawdzenie

[Instrukcja odtworzenia](reproduction.md) zawiera sposób przeliczenia wyników bez obciążenia i polecenia nowej serii. Cztery [testy klasyfikatora](test_events.py) sprawdziły między innymi niewłaściwy PID, klucz, chwilę, brak powiadomienia i stan portu w kontroli. Dwa [testy zapisu](test_recordings.py) oddzielnie zweryfikowały 26 skrótów wejść, osiem różnych kluczy, zdarzenia, oba składniki PrivateUsage, powiązanie ze strumieniami oraz sprzątanie. Te kontrole wykonał autor próby. Przeliczenie przez drugiego recenzenta pozostaje odrębnym krokiem.

```powershell
rtk proxy python -B docs/evidence/IT-0008C/job-events/test_events.py -v
rtk proxy python -B docs/evidence/IT-0008C/job-events/test_recordings.py -v
```
