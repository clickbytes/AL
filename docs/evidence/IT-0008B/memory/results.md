# IT-0008B/AL — skok szczytu pamięci przy odmowie

**Wcześniejsza rezerwacja zmniejszyła skok o 16 384 B we wszystkich trzech parach. Pozostał skok o pełne 8 MiB.** W wersji A przy odmowie szczyt rósł o 8 404 992 B, w B o 8 388 608 B. Suma PrivateUsage obu procesów pozostawała bez zmian. Również VirtualQuery nie wykazało przyrostu testowych stron MEM_COMMIT. [Hipoteza diagnostyczna](plan.md) uzyskała potwierdzenie. **GOV-03 nadal FAIL** według pierwotnego progu. W każdej próbie PeakJobMemoryUsed przekroczył 402 653 184 B.

## Przebiegi

Seria [reserve-01](reserve-01/manifest.json), 2026-12-18 od 14:16:56 UTC. Jeden program managed na Windows x64. W obu wariantach każdy blok ma 8 MiB. A rezerwuje i zatwierdza każdy blok w jednym wywołaniu VirtualAlloc. B najpierw rezerwuje 416 MiB i zatwierdza kolejne podzakresy. We wszystkich sześciu sesjach przyjęto 44 bloki (352 MiB) i odrzucono 45. żądanie z kodem Windows 1455. Próbowano przyznać łącznie 360 MiB na sesję. Kod 1455 w B pochodzi z MEM_COMMIT po udanej rezerwacji. W A dotyczy operacji łącznej.

| Para | Przebieg | Zmiana PrivateUsage przy przygotowaniu (B) | Szczyt przy odmowie (B) | Przyrost szczytu przy odmowie (B) | Spadek sumy PrivateUsage przy zwolnieniu (B) |
|---|---|---:|---:|---:|---:|
| 1 | [01 A](reserve-01/01-A.json) | 0 | 403 521 536 | 8 404 992 | 369 823 744 |
| 1 | [02 B](reserve-01/02-B.json) | 32 768 | 403 374 080 | 8 388 608 | 369 823 744 |
| 2 | [03 B](reserve-01/03-B.json) | 319 488 | 404 037 632 | 8 388 608 | 369 827 840 |
| 2 | [04 A](reserve-01/04-A.json) | 0 | 403 156 992 | 8 404 992 | 369 823 744 |
| 3 | [05 A](reserve-01/05-A.json) | 0 | 403 742 720 | 8 404 992 | 369 819 648 |
| 3 | [06 B](reserve-01/06-B.json) | 36 864 | 403 312 640 | 8 388 608 | 369 819 648 |

[Przeliczenie](reserve-01/summary.json) obejmuje wszystkie trzy pary A/B, B/A, A/B. Każdy skok mieścił się w zakresie 7–9 MiB. Różnice przyrostów A minus B wyniosły 16 384 B, poniżej ustalonej tolerancji 1 MiB. Po ostatnim sukcesie suma PrivateUsage zwiększyła się o 8 404 992 B w obu wariantach, po odmowie o 0 B. Spadek po zwolnieniu różnił się od 352 MiB o mniej niż 2 MiB. Wszystkie próby spełniły warunki porównywalności. Każdy proces sterujący próbą zwrócił kod 1 zgodnie z zachowanym progiem pamięci.

## Trzy pomiary stanu

Właściciel odczytywał szczyt grupy i osobno PrivateUsage PowerShell oraz potomka. Potomek badał stany stron we własnym zakresie przez VirtualQuery i raportował je przez ConPTY. Właściciel potwierdzał każdą obserwację przed następną alokacją lub zwolnieniem. Sygnały zawierały liczbę bajtów w każdym stanie. Adresów nie utrwalano. Przykład z [02 B](reserve-01/02-B.json) pokazuje rozbieżność pomiarów.

| Moment | MEM_COMMIT | MEM_RESERVE | MEM_FREE | Suma PrivateUsage (B) | PeakJobMemoryUsed (B) |
|---|---:|---:|---:|---:|---:|
| Początek | 0 | 0 | 0 | 25 006 080 | 25 010 176 |
| Po rezerwacji | 0 | 416 MiB | 0 | 25 038 848 | 25 165 824 |
| Po 43. sukcesie | 344 MiB | 72 MiB | 0 | 386 580 480 | 386 580 480 |
| Po 44. sukcesie | 352 MiB | 64 MiB | 0 | 394 985 472 | 394 985 472 |
| Po odmowie | 352 MiB | 64 MiB | 0 | 394 985 472 | 403 374 080 |
| Po zwolnieniu | 0 | 0 | 416 MiB | 25 161 728 | 403 374 080 |

W A nie było wstępnej rezerwacji. Po zwolnieniu VirtualQuery potwierdziło MEM_FREE dla 352 MiB w A i 416 MiB w B. Dla B pozostałe 64 MiB były zarezerwowane bez commit aż do zwolnienia całego zakresu. Przygotowanie B miało zmienny koszt w odczycie obejmującym oba procesy, mimo braku zatwierdzonych stron w testowym zakresie. Nie przypisujemy całej zmiany samej rezerwacji.

## Zakres wniosku i decyzja

Na tym hoście rozdzielenie kroków usunęło obserwowaną wcześniej nadwyżkę 16 KiB w przyroście szczytu przy odmowie. Różnica odpowiada czterem stronom po 4096 B. Nie ustalono jej przyczyny. Zmieniło się też rozmieszczenie zakresów. Szczyt jest miarą historyczną. PrivateUsage obejmuje zobowiązania całych procesów, a VirtualQuery wyłącznie badane strony. Nie obserwowaliśmy stanu wewnątrz samego nieudanego wywołania. Wynik nie wyklucza krótkiego przekroczenia i nie uzasadnia automatycznego odejmowania odmowy od szczytu.

Pozostawić trzy odrębne pomiary w kolejnych testach AL. Następny krok to sprawdzenie, czy powiadomienie job da się powiązać z procesem i odmową konkretnego żądania commit. Przed ewentualną zmianą warunku odbioru wymagana jest jawna decyzja o znaczeniu metryki. Dotychczasowy werdykt pozostaje bez zmian.

## Kontrole i odtworzenie

Wszystkie grupy miały 5% CPU, 384 MiB commit i kill-on-close. Odczytano ustawienia przed wznowieniem i po pracy. Każdy PowerShell należał już do innego job przed przydziałem. Polityki nadrzędnej nie zmieniano. Dostępne było ponad 112 mld bajtów pamięci fizycznej przy starcie każdej sesji. Na każdym z 48 przystanków sprawdzono dwa żywe procesy należące do grupy. Czasy utworzenia i oryginalne uchwyty potwierdziły tożsamość przed pracą i po niej. Po jawnym przerwaniu grupy PowerShell i potomek zwrócili 79, w każdym job odczytano 0 aktywnych procesów.

[Odtworzenie](reproduction.md) zawiera polecenia i zakres kontroli. W [projekcie](../../../../spikes/AL.ReserveProbe/) wykorzystano istniejącego właściciela z AL.PtyProbe. Osobne pliki zastępują punkt wejścia i obserwatora tej konkretnej próby. AddressSpace zarządza rezerwacjami, PageMap liczy bajty według stanu, ReserveExperiment obsługuje sekwencję kroków. Zmiana sposobu badania stron nie wymaga modyfikacji nadzoru procesów.

[Kontrole odczytu](test_evidence.py) przeszły w czterech testach. Odtworzono podsumowanie, porównano 34 skróty z manifestu, sprawdzono wszystkie 288 rekordów strumienia i odrzucono osiem zaburzonych kopii w pamięci, w tym brak potwierdzenia sprzątania i błąd rezerwacji. Polecenie kontrolne to `rtk proxy python -B docs/evidence/IT-0008B/memory/test_evidence.py -v`.
