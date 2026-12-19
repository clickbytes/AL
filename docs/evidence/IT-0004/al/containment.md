# IT-0004/AL/01–02 — start i zamknięcie drzewa

**Obie próby zaliczone zgodnie z [planem](../plan.md). GOV-02 pozostaje częściowe.** Bazą był [interaktywny PTY-01](../../IT-0003/al/pty.md), który uruchamiał proces bez Job Object. Dodany tryb `--containment` potwierdza kontrolę nad PowerShell i jednym zwykłym potomkiem, odmowę startu przy braku uprawnień i zatrzymanie drzewa. Ponowne użycie PID przez Windows — NOT RUN. Nie wymuszano masowego tworzenia procesów.

| Dowód | AL/02, odmowa | AL/01, przydział | Stan końcowy |
|---|---|---|---|
| [01](containment-01.json) | 23 ms, PID 4056, Windows 5, exit 80 | 271 ms, PID 18376 i 21324, exit 79 i 79 | 0 aktywnych w obu grupach |
| [02](containment-02.json) | 20 ms, PID 20944, Windows 5, exit 80 | 223 ms, PID 19632 i 18236, exit 79 i 79 | 0 aktywnych w obu grupach |

Proces testowy zwrócił 0 w obu przebiegach. [Regresja PTY-01](pty-regression.json) zaliczona na tym samym wydaniu, oba kody 0 po 523 ms od rozpoczęcia scenariusza. Po próbach Get-Process nie znalazło testowanych PID. O rozstrzygnięciu decydują uchwyty, kody i odczyty job. Czas każdej części obejmuje także sprzątanie przez Dispose. To próby funkcjonalne, bez rozgrzewki.

## Metoda

1. Najpierw odmowa, potem kontrola dodatnia. Obie uruchamiają identyczną komendę przez CreateProcessW z CREATE_SUSPENDED i ConPTY. Każda ma odrębną anonimową grupę z KILL_ON_JOB_CLOSE i limitem dwóch procesów. Na każdą parę powstaje nowy katalog tymczasowy. Pierwszą instrukcją skryptu jest zapis `entered` do pliku. Przed przydziałem, przed wznowieniem i po odmowie pliku nie może być. Kontrola dodatnia musi odczytać oczekiwaną treść. Na końcu usuwane są wyłącznie ten plik i pusty katalog.
2. W AL/02 DuplicateHandle ogranicza kopię uchwytu do JOB_OBJECT_QUERY. AssignProcessToJobObject zwróciło FALSE z ERROR_ACCESS_DENIED (5). IsProcessInJob wykazało brak członkostwa. Nie wywołano ResumeThread. TerminateProcess z kodem 80 zakończyło proces przez jego oryginalny uchwyt. Nawet niespodziewany sukces przydziału w tym wariancie prowadzi do zakończenia bez wznowienia oraz wyniku FAIL.
3. W AL/01 IsProcessInJob wykazało członkostwo przed ResumeThread. Licznik aktywnych procesów z QueryInformationJobObject wynosił 1. ResumeThread zwróciło poprzedni licznik zawieszeń równy 1. PowerShell uruchomił zwykłego potomka bez jawnego przypisywania go do grupy. Potomek zgłosił PID i czas utworzenia z GetProcessTimes, po czym czekał na wejście. Właściciel otworzył uchwyt z QUERY_LIMITED_INFORMATION i SYNCHRONIZE, porównał czas utworzenia, sprawdził oba żywe procesy, członkostwo potomka i licznik grupy 2. Dopiero wtedy wysłał `g` i otrzymał `AL-WORK-1` przez ConPTY. Dowód dotyczy chwili przed testową pracą, po uruchomieniu kodu zgłaszającego tożsamość.
4. TerminateJobObject z kodem 79 zakończyło oba procesy. WaitForSingleObject i GetExitCodeProcess sprawdziły oba utrzymywane uchwyty, a licznik aktywnych procesów spadł do zera. Testowana polityka to jawne przerwanie syntetycznego obciążenia. Nie badano wymuszonej awarii właściciela, ucieczki przez brokera, zagnieżdżonych polityk ani stopniowego zamykania prawdziwych zadań.

## Kontrakt dla SG/01

JSON v1 zawiera `schemaVersion`, `status`, `started` (UTC), `probeSha256` opublikowanego AL.PtyProbe.dll, środowisko i dwa obiekty wynikowe. `commandSha256` to SHA-256 tekstu wiersza polecenia w UTF-8 bez końcowego NUL. Musi być równy w obrębie pary. Zmienia się między uruchomieniami z uwagi na unikatowy katalog znacznika. `elapsedMs` to czas monotoniczny części w ms. Wartość null oznacza brak pomiaru lub nieobecny proces. Zero jest wynikiem pomiaru, a false wynikiem ujemnym. `assignmentError=0` oznacza powodzenie API i jest wpisywane jawnie. Wymagać obu statusów PASS, zgodności komend, źródła i oczekiwanych obserwacji.

| Pole | negative | positive |
|---|---|---|
| assignmentSucceeded / assignmentError | false / 5 | true / 0 |
| rootMemberBeforeResume / activeBeforeResume | false / 0 | true / 1 |
| markerBeforeResume / markerCreated | false / false | false / true |
| previousSuspendCount / resumed | null / false | 1 / true |
| childMember / activeWithChild / workAcknowledged | null / null / null | true / 2 / true |
| rootExitCode / childExitCode / activeAfter | 80 / null / 0 | 79 / 79 / 0 |

Pola `rootPid` i `childPid` są identyfikatorami procesów w danym przebiegu. Wartości FILETIME zapisano dziesiętnie jako tekst dla zachowania pełnej precyzji. `childReportedFileTime` i `childCreatedFileTime` muszą być identyczne w kontroli dodatniej. Nieznany wynik, brak danych lub błąd innego API nie potwierdzają oczekiwanej odmowy.

## Odtworzenie i przegląd

Windows 10.0.19044 x64, SDK 10.0.403, runtime .NET 10.0.14, PowerShell 7.6.6. [Skróty wejść](sources.sha256) odzwierciedlają bajty plików w czasie pomiaru. Z katalogu repozytorium opublikować wersję managed, uruchomić dwukrotnie drugie polecenie i raz trzecie.

```powershell
rtk proxy dotnet publish spikes/AL.PtyProbe -c Release --no-self-contained --artifacts-path "$env:TEMP/AL-Pty-w4"
rtk proxy "$env:TEMP/AL-Pty-w4/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe" --containment "C:/Program Files/PowerShell/7/pwsh.exe"
rtk proxy "$env:TEMP/AL-Pty-w4/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe" "C:/Program Files/PowerShell/7/pwsh.exe"
```

W [kodzie](../../../../spikes/AL.PtyProbe/) ConsoleProcess utrzymuje uchwyt wątku i proces uruchomiony przez właściciela, ProcessLease umożliwia obserwację bez prawa kończenia potomka. JobObject odpowiada za politykę i zamknięcie grupy, ControlledScript za znacznik i uzgodnienie tożsamości, Containment za wymagania próby. Ścieżka błędu zwalnia uchwyty przez using. Gdy rodzic wciąż działa, ConsoleProcess kończy go przez uchwyt, a zamknięcie grupy przerywa pozostałe procesy. Potomek ma timer 15 s, właściciel 45 s. Zmianę limitów CPU i pamięci w IT-0005 umieścić w JobObject. Pomiary i cykl życia klienta pozostawić poza klasą uruchamiającą proces.
