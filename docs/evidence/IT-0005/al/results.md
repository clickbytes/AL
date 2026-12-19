# IT-0005/AL — limity i ciągłość sesji

**GOV-01 PASS, SESS-01 PASS w próbie lokalnej, GOV-03 FAIL.** [Plan](../plan.md) wymagał, by szczyt pamięci grupy nie przekroczył 384 MiB. Windows odmówił alokacji, ale odczytany szczyt był wyższy. R00 pozostaje otwarte. Utrzymać dotychczasową bramkę i oddzielnie zbadać, jaki kontrakt ma spełniać limit pamięci w produkcie.

Punktem wyjścia była [kontrola drzewa z IT-0004](../../IT-0004/al/containment.md). W każdej próbie nowa sesja ConPTY z PowerShell i jednym potomkiem miała ten sam układ zabezpieczeń. Właściciel utworzył anonimowy Job Object z kill-on-close i limitem dwóch procesów. Przypisał zawieszony PowerShell i przed wznowieniem odczytał stan limitów i członkostwo. Potomek czekał na rozpoczęcie obciążenia do sprawdzenia tożsamości i grupy. Host zgłosił 16 procesorów logicznych i istniejące przypisanie PowerShell do innej grupy przed naszą operacją. Nie znamy polityki nadrzędnej. Nie zmieniano jej.

Windows 10.0.19044 x64, SDK 10.0.403, .NET 10.0.14, PowerShell 7.6.6. W każdym pomiarze zastosowano JobMemoryLimit 402 653 184 B oraz limit CPU 5% lub 15%. Każde uruchomienie zakończyło się kodami 79 dla obu procesów po TerminateJobObject i licznikiem 0. Wynik EXIT 1 samego programu pomiarowego oznacza niezaliczoną próbę, niezależnie od poprawnego sprzątania.

## GOV-01

Właściciel odczytywał TotalUserTime i TotalKernelTime całej grupy, w której potomek wykonywał obliczenia na czterech wątkach. Po rozgrzewce 2,10–2,12 s zebrał 11 odczytów, czyli 10 przedziałów w każdym z sześciu przebiegów. Średnia procentowa to 100 × przyrost sumy obu czasów CPU / przyrost czasu monotonicznego / 16. Wszystkie trzy czasy podano w jednostkach 100 ns. Z pełnych liczników sprawdzono ponownie średnie i obecność każdej próbki postępu w strumieniu. W każdym przypadku licznik wzrósł.

| Surowa próba | Limit | Czas po rozgrzewce | Średnia | Zakres krótkich próbek | Licznik początek → koniec |
|---|---:|---:|---:|---:|---:|
| [03](run-02/03-cpu5.json) | 5% | 10,173 s | 4,694% | 2,60–5,99% | 48 103 → 217 632 |
| [04](run-02/04-cpu15.json) | 15% | 10,187 s | 14,916% | 13,09–17,25% | 114 546 → 671 446 |
| [05](run-02/05-cpu15.json) | 15% | 10,157 s | 13,393% | 6,26–16,52% | 137 084 → 647 759 |
| [06](run-02/06-cpu5.json) | 5% | 10,155 s | 4,760% | 3,07–6,15% | 39 819 → 218 554 |
| [07](run-02/07-cpu5.json) | 5% | 10,171 s | 4,618% | 2,69–5,86% | 39 860 → 233 326 |
| [08](run-02/08-cpu15.json) | 15% | 10,182 s | 12,555% | 5,56–17,32% | 121 984 → 604 358 |

[Mediany](run-02/comparison.json) wyniosły 4,694% i 13,393%. Przewaga kontroli 8,699 pp przekroczyła wymagane 3 pp. Każda średnia spełniła warunek limit + 2 pp. Dwie próby 15% miały pojedyncze przedziały powyżej 17%. Tolerancję określono dla pełnego okna. Pomiar czasu CPU przybliża kwotę cykli. Nie wykazano stałej górnej granicy dla każdej sekundy ani niezależności od polityki hosta.

## SESS-01

[Osobny przebieg z limitem 5%](run-02/02-session.json) nie wszedł do serii średnich. Trzy procesy klienckie otrzymały przez własne przekierowane rury ten sam identyfikator sesji, generację 1, właściciela 6264, PowerShell 21336 i potomka 22068. Właściciel sprawdził zwrotny zapis danych, tożsamość obu procesów na utrzymywanych uchwytach i odpowiedź potomka przez ConPTY na każde wejście.

| PID klienta | Odpowiedź PTY | Zamknięcie | Licznik po wyjściu → podczas nieobecności |
|---|---|---|---:|
| 11016 | AL-ACK-a | zwykłe, 0 | 15 573 → 17 140 |
| 23272 | AL-ACK-b | wymuszone, −1 | 26 583 → 27 891 |
| 20988 | AL-ACK-c | zwykłe, 0 | 27 891 → 37 203 |

Ostatni klient potwierdził działanie wejścia po awarii poprzedniego. Właściciel i czytnik PTY działali stale. Ta próba nie obejmuje samodzielnego odnajdywania brokera przez obcy proces, autoryzacji, przywracania obrazu, restartu właściciela ani ponownego użycia PID.

## GOV-03

W każdej próbie 44 alokacje VirtualAlloc po 8 MiB z zapisem na każdej stronie dały 352 MiB utrzymywanych bloków. Żądanie 45. bloku zakończyło się kodem Windows 1455. Żądano łącznie 360 MiB z dopuszczonych 416 MiB. Do limitu grupy wchodzi też pamięć obu procesów poza tymi blokami. Wymagany szczyt to najwyżej 402 653 184 B.

| Próba | PeakJobMemoryUsed po odmowie | Ocena |
|---|---:|---|
| [01](run-01/01-memory.json) | 403 603 456 B | FAIL |
| [02](run-02/01-memory.json) | 404 008 960 B | FAIL |
| [Diagnostyka 01](detail-01/01.json) | 404 668 416 B | FAIL |
| [Diagnostyka 02](detail-01/02.json) | 404 652 032 B | FAIL |

Wersja pierwotna mierzyła szczyt po zwolnieniu bloków. Po dwóch próbach zapisano [plan diagnostyki](memory-plan.md). Właściciel odczytał PeakJobMemoryUsed i sumę PrivateUsage z GetProcessMemoryInfo na żywych uchwytach po każdej próbie alokacji, przed zwolnieniem bloków.

| Diagnostyka | Szczyt i suma PrivateUsage po 44. sukcesie | Przyrost sumy 43 → 44 | Przyrost szczytu 44 → odmowa | Przyrost sumy 44 → odmowa |
|---|---:|---:|---:|---:|
| 01 | 396 263 424 B | 8 404 992 B | 8 404 992 B | 0 B |
| 02 | 396 247 040 B | 8 404 992 B | 8 404 992 B | 0 B |

Obie obserwacje są zgodne z hipotezą, że raportowany szczyt uwzględnia odrzucone żądanie. Nie zaobserwowano przyrostu prywatnego commit między punktami przed odmową i po niej. Brakuje obserwacji wewnątrz samego wywołania. Suma PrivateUsage nie zastępuje metryki job i nie rozstrzyga o chwilowych stanach rozliczeń. Kryterium GOV-03 pozostaje niespełnione. Kolejny eksperyment powinien osobno mierzyć akceptowany commit i szczyt dla różnych wielkości odrzuconych żądań przy niezmienionym limicie.

## Odtworzenie

[Pliki wejściowe pomiaru](sources.sha256) i [wersja z diagnostyką](sources-detail.sha256) mają odrębne skróty. W JSON `probeSha256` wskazuje opublikowaną AL.PtyProbe.dll. Pierwsza wersja skryptu zatrzymała serię po [ujemnym wyniku pamięci](run-01/01-memory.json). [Obecny skrypt](measure.ps1) zachowuje ujemny wynik i wykonuje pozostałe próby po sprawdzeniu, że w job pozostało zero procesów. Na końcu zwraca błąd, jeśli choć jedna próba zawiodła. Oba pierwotne pomiary pamięci wykorzystywały identyczny program. Tryb `memory-detail` występuje dopiero w późniejszej wersji. Pole `stream` to Base64 z surowych bajtów odczytanych do chwili zatrzymania próby. Nie kierować ich bezpośrednio do terminala.

Z katalogu repozytorium w PowerShell 7 x64, przy 16 procesorach logicznych i bez równoległych pomiarów, wykonać poniższe polecenia. Wskazać nieistniejący katalog wyjściowy. Przed każdą próbą program wymaga obciążenia pamięci poniżej 85%, co najmniej 2 GiB dostępnej pamięci fizycznej oraz co najmniej 1 GiB dostępnego commit po stronie właściciela. Potomek ponownie sprawdza pamięć fizyczną przed każdą alokacją. Timery bezpieczeństwa to 30 s dla obciążenia i 45 s dla właściciela na jedno uruchomienie.

```powershell
rtk proxy dotnet publish spikes/AL.PtyProbe -c Release --no-self-contained --artifacts-path "$env:TEMP/AL-Pty-check"
$probe = "$env:TEMP/AL-Pty-check/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe"
rtk proxy pwsh -NoLogo -NoProfile -File docs/evidence/IT-0005/al/measure.ps1 -Probe $probe -Destination "$env:TEMP/AL-Pty-check-run"
rtk proxy $probe --measure memory-detail "$PSHOME/pwsh.exe"
rtk proxy $probe --measure memory-detail "$PSHOME/pwsh.exe"
rtk proxy $probe --containment "$PSHOME/pwsh.exe"
rtk proxy $probe "$PSHOME/pwsh.exe"
```

Wyniki regresji przed diagnostyką to [PTY-01](pty-regression.json) i [GOV-02](containment-regression.json), a po diagnostyce [PTY-01](detail-01/pty-regression.json) i [GOV-02](detail-01/containment-regression.json). Wszystkie cztery próby przeszły w zakresie IT-0003 i IT-0004. Po dodaniu diagnostyki nie powtarzano całej serii CPU. Nie zmieniano uruchamiania przez CreateProcessW.

W [prototypie](../../../../spikes/AL.PtyProbe/) JobObject ustawia i odczytuje limity, ResourceTrial utrzymuje uchwyty i koordynuje próbę, SessionClient obsługuje połączenia i cykl życia klienta. Klient nie otrzymuje uchwytów do job ani PTY. CpuLoad i MemoryLoad generują obciążenia, CpuMeasurement i MemoryMeasurement oceniają wyniki. MemoryDiagnostic dodaje punkty odczytu za pomocą opcjonalnej funkcji bez wpływu na drogę zwykłego pomiaru. Rozszerzenie eksperymentu o nową wielkość bloku wymaga zmiany generatora i granicy łącznych żądań. Nie powinno zmieniać sposobu uruchamiania powłoki ani transportu klienta.
