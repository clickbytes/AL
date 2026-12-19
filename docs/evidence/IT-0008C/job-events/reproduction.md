# IT-0008C/AL — odtworzenie i znaczenie pól

[Plan](plan.md) rozdziela zachowanie pamięci, stan strony i powiadomienia systemu. Na hoście referencyjnym obowiązują ograniczenia i warunki uruchomienia opisane w tym planie. Z katalogu repozytorium polecenie poniżej weryfikuje zachowane wyniki bez uruchamiania programów pomiarowych.

```powershell
rtk proxy python -B spikes/AL.JobEventsProbe/verify.py docs/evidence/IT-0008C/job-events/events-01
```

W celu pozyskania nowej serii użyć świeżego katalogu w TEMP, środowiska Windows x64 z SDK .NET 10, Pythonem 3.10+ i PowerShell 7 oraz wolnego okna bez innych obciążeń. Sprawdzić zgodność źródeł i nie podmieniać skrótów historycznych. Niewłaściwe wersje wspólnych plików zatrzymają skrypt przed rozpoczęciem serii.

```powershell
$art = "$env:TEMP/AL-job-events-$([guid]::NewGuid())"
rtk proxy dotnet publish spikes/AL.JobEventsProbe -c Release --no-self-contained --artifacts-path $art
if ($LASTEXITCODE) { throw 'publish' }
$exe = "$art/publish/AL.JobEventsProbe/release_win-x64/AL.JobEventsProbe.exe"
rtk proxy python -B spikes/AL.JobEventsProbe/run.py $exe "$art/data"
if ($LASTEXITCODE) { throw 'Inspect the incomplete series and confirm cleanup' }
rtk proxy python -B spikes/AL.JobEventsProbe/verify.py "$art/data"
```

[Program](../../../../spikes/AL.JobEventsProbe/) korzysta z istniejących źródeł AL.PtyProbe i AL.ReserveProbe poprzez linki w projekcie. JobPort obsługuje prywatny port i przypisuje chwilę odczytu. ReservedArena operuje tylko na pamięci procesu testowego. ChildSession wykonuje jedną operację na zgodę właściciela, a AllocationTrace zapisuje okna obserwacji. EventTrial nadaje limity i odpowiada za tożsamość oraz sprzątanie. [Skrypt uruchomienia](../../../../spikes/AL.JobEventsProbe/run.py) zapisuje przed pierwszym przebiegiem wersję Pythona i skróty plików źródłowych, planu, listy bazowej, EXE, DLL i programu pwsh. Każdy eksperyment ma swój plik JSON i kod wyjścia.

## Jak czytać surowy wynik

- `control` oznacza ograniczenie prób do 24 udanych bloków. Ustawienie limitu przyznawania pamięci nie zmienia się w trakcie sesji. `beforeResume` oraz `afterWork` to odczyty właściwości grupy. `root` i `child` zawierają PID i czas utworzenia z utrzymywanych uchwytów. `completionKey` identyfikuje przypisanie portu w tym przebiegu.
- `points` zapisuje kolejne kroki. W kroku commit pola `before` i `after` odnoszą się do całego bloku 8 MiB. R oznacza MEM_RESERVE, C oznacza MEM_COMMIT. `committed`, `reserved` i `free` dotyczą całego badanego zakresu, wartości podano w bajtach. Właściciel odczytuje osobno PrivateUsage obu procesów i szczyt grupy. `stream` to zapis ConPTY w Base64. Sprawdzać po dekodowaniu, bez wysyłania sekwencji do terminala.
- `packets` zawiera pakiety odczytane przez GetQueuedCompletionStatus. `sequence` określa krok powiązany z chwilą odbioru. −1 oznacza obserwację poza operacjami alokacji, rezerwacji i zwolnienia. `receiptUs` mierzy czas pobrania od początku życia czytnika. `sendUs`, `responseUs` oraz `endUs` z tej samej osi mierzą zgodę na następny krok, odczyt odpowiedzi potomka i zakończenie obserwacji kolejki. Właściciel pobiera pakiety synchronicznie. Nie wolno wyznaczać z tych czasów opóźnienia emisji przez jądro.
- `startup` obejmuje sygnały przed rozpoczęciem próby, `before` oznacza opróżnienie kolejki **przed** przekazaniem zgody, `response` po odczycie odpowiedzi i `grace` dodatkowe oczekiwanie po ostatnim przydziale lub odmowie. `recovered` dotyczy odpowiedzi na klawisz z po zwolnieniu badanego zakresu, a `stopped` odczytu po zatrzymaniu grupy.
- `completed=true` i kod 0 potwierdzają zakończenie zbierania danych oraz sprzątanie. [Weryfikator](../../../../spikes/AL.JobEventsProbe/verify.py) oddzielnie oblicza `allocationPrediction`, `packetPrediction` i `aboveCapCount`. Ostatnia wartość zlicza surowe szczyty ponad limitem, bez żadnego odejmowania odmów. Test nie przyznaje PASS całemu GOV-03.
