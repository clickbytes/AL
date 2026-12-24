# GOV-03 · jak potwierdzić odmowę przekroczenia commit grupy

2026-12-18, 14:49 UTC. **Decyzja o metodzie przed próbą łączoną.** Dotyczy bramki technologicznej AL/R00 na badanym Windows x64. Oceny historyczne pozostają w archiwum.

## Dlaczego dwa wyniki

[§13 oraz §14.2](../../START.MD) wymagają rzeczywistego ograniczenia commit drzewa procesów i kontrolowanej reakcji. W [pierwotnej próbie](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0008/combined/results.md) dodano warunek, by PeakJobMemoryUsed nigdy nie przewyższył limitu. Warunek został obalony. [Wstępna rezerwacja](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0008B/memory/results.md) i zmiana wielkości kroku ujawniły, że wartość szczytowa rośnie również wtedy, gdy żądanie kończy się odmową, badane strony pozostają nieprzyznane i odczyty obu procesów pozostają bez zmian. Nie znamy przebiegu wewnątrz wywołania. Nie odejmujemy od szczytu rozmiaru żądania ani tolerancji.

[Kontrakt JOB_OBJECT_LIMIT_JOB_MEMORY](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information) dotyczy skutku żądania przekraczającego wspólny limit. [PeakJobMemoryUsed](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information) zachowujemy jako osobne maksimum historyczne. Przed kolejną próbą przyjmujemy kryterium v2, które wymaga zarówno odmowy, jak i dowodów stanu grupy, stron i sesji.

- Zmiana limitu z 384 na 320 MiB zmniejszyła pulę przyznaną potomkowi o osiem bloków po 8 MiB w [trzech parach](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0008C/job-events/results.md).
- Przy niezmienionym limicie 384 MiB dodatkowe 32 MiB rodzica zmniejszyły pulę potomka o cztery bloki we wszystkich [trzech parach A/B](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0008C/group-commit/results.md). W 322 punktach pomiaru bieżący odczyt grupy U zgadzał się z sumą PrivateUsage obu procesów P. [Recenzja metody](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0008C/review/method.md) i [odtworzenie](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0008C/review/group.md) dokumentują ograniczenia.
- U pochodzi z klasy 28 według [implementacji Microsoft hcsshim](https://github.com/microsoft/hcsshim/blob/main/internal/winapi/jobobject.go). Jest to diagnostyka dla skalibrowanego hosta. Nie zakładamy dostępności tego interfejsu na innym Windows. Brak lub niespójność danych nie może dać PASS.

## Warunki w tej samej sesji

Akceptuję [plan łączony](https://github.com/clickbytes/AL/tree/19a8f4c/docs/evidence/IT-0008C/combined/plan.md) przed pomiarami. Wymagam kompletnej kontroli błędu startu, kontroli poniżej progu i trzech pełnych powtórzeń. W każdym obowiązuje cały protokół, w tym odczyt limitu i flagi 0x200, zapas pamięci hosta, członkostwo i identyczność procesów, CPU, ciągłość po awarii klienta B, odmowa i reakcja na nowe wejście C, jawny stop oraz pusta grupa. Kontrola poniżej progu wymaga poprawnych alokacji bez odmowy. Powtórzyć odczyt CPU według zarejestrowanego okna, bez zmiany tolerancji.

W sesjach granicznych każdy punkt pomiarowy ma spełniać U ≤ L i P ≤ L. Przed odmową U ≤ L < U + 8 MiB i analogicznie P. Żadnego udanego przydziału ponad przyjęty budżet. Nie dopuścić przyrostu badanego commit przy odmowie. Zweryfikować kod, stan całego zakresu, zwolnienie i zdarzenie właściwej grupy oraz PID. [Powiadomienie na porcie](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_associate_completion_port) wzmacnia identyfikację przyczyny. Brak pakietu pozostawia ten element nierozstrzygnięty.

Po uzyskaniu niezależnego odtworzenia powyższych wyników można uznać zachowanie GOV-03 v2 w R00 na tej konfiguracji. Próg pierwotny nadal oceniać oddzielnie. Decyzję R00 podejmować po ponownym sprawdzeniu wszystkich pozostałych kryteriów. W razie rozbieżności najpierw ustalić jej źródło.

## Skutki dla produktu

Nie przedstawiać tego wyniku jako zapewnienia o chwilowym użyciu wewnątrz jądra. Oddzielić w telemetrii ustawioną politykę, możliwość jej potwierdzenia, aktualny odczyt, maksimum, ostatnią odmowę i podstawę pomiaru. Przed R04 sprawdzić inne wersje Windows, zagnieżdżone grupy, równoczesne żądania wielu potomków i zachowanie po utracie diagnostyki. Przy błędzie ustawienia wymaganego limitu utrzymać odmowę startu.
