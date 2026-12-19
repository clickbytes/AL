# IT-0007/AL — awaria klienta, utrata właściciela i tożsamość

**SESS-01 PASS dla dwóch obciążeń. Utrata właściciela 3/3 PASS. GOV-02 częściowe.** Zgodnie z [planem](../plan.md) odróżniono wymuszoną awarię klienta od zakończenia procesu będącego jedynym właścicielem job. W próbkach nie zaobserwowano naturalnego ponownego użycia PID. [GOV-03 z IT-0005](../../IT-0005/al/results.md) pozostaje FAIL. Tu nie powtarzano testu alokacji, a odczytanie skonfigurowanego limitu nie zalicza ochrony pamięci.

## Klient

Podczas obu przebiegów potomek PowerShell wykonywał obliczenia na czterech wątkach w tym samym Job Object co powłoka. Zanim wznowiono PowerShell, odczytano limity CPU i 384 MiB commit grupy. Po potwierdzeniu członkostwa i tożsamości potomka rozpoczęto obciążenie. Każdy przebieg używał trzech osobnych procesów klienta. Pierwszy odłączył się normalnie. Drugi został zakończony przez właściciela po potwierdzeniu wejścia. Trzeci obsłużył nowe wejście po utracie poprzedniego klienta.

| Dowód | PID PowerShell / potomek | Po odłączeniu pierwszego klienta | Po awarii drugiego | Wejście trzeciego |
|---|---|---|---|---|
| [5% CPU](session.json) | 22848 / 14768 | 13 702 → 23 426 | 24 773 → 33 846 | AL-ACK-c |
| [15% CPU](session15.json) | 12704 / 20240 | 13 357 → 22 578 | 32 277 → 41 743 | AL-ACK-c |

W obu przypadkach klient zwrócił ten sam identyfikator sesji, generację 1 i poprawne PID właściciela oraz procesów. Właściciel zweryfikował też oryginalne uchwyty i czasy utworzenia. Kody wyjścia klientów wyniosły 0, −1 i 0. Po jawnym zamknięciu grupy oba procesy zakończyły się kodem 79, a odczytana liczba aktywnych procesów wynosiła zero. Przesłane znaczniki wejścia zachowano w polu `stream` jako Base64. Jak w IT-0005 użyto prywatnych rur klienta i zaufanego lokalnego właściciela. Nie badano odzyskiwania stanu VT ani restartu właściciela.

## Właściciel

Nadzorca uruchomił osobny proces właściciela, który założył Job Object z KILL_ON_JOB_CLOSE, limitem 2 procesów, 5% CPU i 384 MiB commit. Właściciel przekazał przez stdout stany liczników oraz tożsamości procesów. Nadzorca nie otrzymał uchwytu job. Zweryfikował PID i czas utworzenia właściciela z obiektem Process ze startu, a dla PowerShell i potomka otworzył i zachował wyłącznie uchwyty z QUERY_LIMITED_INFORMATION i SYNCHRONIZE. Sprawdził oba czasy utworzenia i stan życia przed wywołaniem Kill na samym właścicielu.

| Próba | Licznik przed awarią | Właściciel | PowerShell | Potomek | Sprzątanie awaryjne |
|---|---|---:|---:|---:|---|
| [01](crash-01.json) | 4784 → 13 369 | 0,701 ms | 16,694 ms | 16,947 ms | brak |
| [02](crash-02.json) | 8524 → 16 345 | 0,814 ms | 22,163 ms | 6,259 ms | brak |
| [03](crash-03.json) | 5494 → 14 955 | 0,772 ms | 11,311 ms | 11,462 ms | brak |

Czas monotoniczny od wywołania Kill do zaobserwowania końca procesu. Oba uchwyty były sygnalizowane w zadanym wspólnym oknie 5 s. Każdy właściciel zakończył się kodem −1, oba obserwowane procesy kodem 0. To wynik dla połączonego cyklu życia ConPTY i Job Object. Zamknięcie obu typów uchwytów następuje podczas awarii. Próba nie rozdziela ich wpływu ani nie mierzy licznika już niedostępnego job. Dodatkowo po każdym przebiegu nie znaleziono trzech badanych PID.

Po przekroczeniu terminu wynik ma być FAIL. Dla ewentualnego żywego procesu nadzorca zapisuje jego PID w `emergencyStops`, otwiera uchwyt z dodatkowym prawem zakończenia i ponownie porównuje tożsamość przed interwencją. Nigdy nie używa masowego zatrzymania drzewa. Przed gotowością do awarii zamknięcie rury umożliwia normalne wyjście właściciela i zamknięcie grupy. Potomek ma własny limit 30 s, właściciel 45 s. Nie wymuszano zawieszenia ścieżki awaryjnej.

## Tożsamość

W każdej z trzech prób dla prawdziwego PID potomka sprawdzono dwie pary. Z czasem utworzenia zmienionym o jedną jednostkę FILETIME (100 ns) TryOperate odrzuciło operację bez wywołania funkcji. Dla właściwej pary odczyt tożsamości wykonano dokładnie raz. [Audyt](pid-audit.ps1) obejmował tylko własne zachowane przebiegi IT-0004, IT-0005 i IT-0007 zawierające PID i czas utworzenia. [Wynik](pid-audit.json) to 21 plików, 50 par i 50 różnych PID. Nie wymuszano obrotu PID ani nie obserwowano cudzych procesów. Test ze zmienionym czasem nie dowodzi zachowania systemu przy faktycznym recyklingu PID. W następnych zwykłych próbach należy nadal zbierać pary i porównywać je z tym zbiorem.

## Odtworzenie

Windows 10.0.19044 x64, SDK 10.0.403, .NET 10.0.14, PowerShell 7.6.6, 16 procesorów logicznych. [Skróty źródeł](sources.sha256). Z katalogu repozytorium opublikować wersję managed. Polecenie z `--crash` wykonać trzy razy sekwencyjnie. Audyt czyta zarchiwizowane wyniki.

```powershell
rtk proxy dotnet publish spikes/AL.PtyProbe -c Release --no-self-contained --artifacts-path "$env:TEMP/AL-Pty-w7"
$probe = "$env:TEMP/AL-Pty-w7/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe"
rtk proxy $probe --measure session "$PSHOME/pwsh.exe"
rtk proxy $probe --measure session15 "$PSHOME/pwsh.exe"
rtk proxy $probe --crash "$PSHOME/pwsh.exe"
rtk proxy pwsh -NoLogo -NoProfile -File docs/evidence/IT-0007/al/pid-audit.ps1
rtk proxy $probe --containment "$PSHOME/pwsh.exe"
rtk proxy $probe "$PSHOME/pwsh.exe"
```

[Regresja kontrolowanego startu](containment-regression.json) i [regresja PTY-01](pty-regression.json) przeszły. W [prototypie](../../../../spikes/AL.PtyProbe/) OwnerHandshake odpowiada za próg gotowości do przerwania i sygnalizację, CrashSupervisor obserwuje awarię i obsługuje jej niepowodzenie, a ProcessLease odrzuca błędną tożsamość przed operacją. Zmiana protokołu klienta w SessionClient nie wymaga przyznania nadzorcy uchwytu job.
