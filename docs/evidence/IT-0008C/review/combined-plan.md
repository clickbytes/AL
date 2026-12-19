# IT-0008C — niezależna recenzja próby łączonej

Przegląd [ADR GOV-03](../../../adr/GOV03.md), [planu](../combined/plan.md), [implementacji](../../../../spikes/AL.CombinedCommitProbe) i źródeł linkowanych. Bez uruchamiania próby systemowej. **Nie uznawać samego PASS walidatora za zamknięcie R00.** Poniższe kontrprzykłady dotyczą sztucznych danych testowych. Nie stwierdzają błędu w rzeczywistych nagraniach.

## Sprawdzone przypadki fałszywie dodatnie

W katalogu AL.CombinedCommitProbe przez RTK i Python -B wywołałem kolejno na świeżym `d = test_offline.joined()` poniższe pojedyncze zmiany w pamięci, następnie `audit(d, "limit", 0)`. Każdorazowo CPU, ciągłość i v2 nadal dały PASS.

| Zmiana | Zalecenie przed uznaniem wyniku |
|---|---|
| `d["points"][3]["usage"]["currentBytes"] = 1` | U mniejsze od 24 MiB dotkniętych stron potomka. Sprawdzić dolne granice U i P względem przyznanego zakresu w każdym punkcie oraz rozbieżności U−P. Sama kalibracja ostatniego sukcesu i zwolnienia tego nie wykrywa. |
| `d["session"]["checks"][7]["usage"]["peakBytes"] = 999999999` | Sprawdzić monotoniczność i zgodność obu źródeł szczytu z końcowym maksimum. Historycznej nadwyżki nie przenosić do v2, ale sprzeczność danych wyjaśnić. |
| `timeUs = 0` w pierwszych sześciu checkpointach | Wymagać, aby przedział start–measured obejmował czas do ostatniej próbki CPU z uwzględnieniem przeliczenia 100 ns na µs. Obecnie 12 s pomiaru mieści się w zerowym przedziale. |
| Pakiet 10 w fazie response z receiptUs równym sendUs przed responseUs | Klasyfikator sprawdza jedynie sendUs…endUs. W DetachedAllocation.Exchange odczyt portu następuje dopiero po responseUs. Wymagać responseUs ≤ receiptUs ≤ endUs w obu fazach pobrania. |

Również istniejący test `test_startup_error` przyjmuje startupCleanup PASS mimo odziedziczonych z udanej sesji recovered=true, sameProcesses=true i obecnego parentAfter. Przy błędzie przed Resume wymagać pustych wszystkich późniejszych obserwacji, w tym initialTree, afterWork i afterUsage, oraz recovered=false. Dla zamrożonej serii sprawdzić powyższe niezależnie, zachować pierwotny kod i surowe dane.

## Stop i granice decyzji

- Po udanym przypisaniu CombinedTrial.Execute chroni także Admit i przygotowanie rodzica przez finally. Stop dotyczy własnego job, odczyt końca potomka wymaga wcześniejszego potwierdzenia tożsamości. Nie znalazłem ścieżki zatrzymywania obcego procesu po samym PID. Przerwanie właściciela watchdogiem lub timeoutem może ominąć jawny stop. Kill-on-close jest ochroną awaryjną. Bez odczytu exitów i pustej grupy brak potwierdzenia sprzątania.
- Startup-stop wstrzykuje wyjątek **po udanym przypisaniu**. [START.MD §13](../../../../START.MD) wiersze 1011 i 1015 wymagają osobnego dowodu odmowy samego przypisania przed wykonaniem kodu. Do decyzji dołączyć również dowód AOT typed operation i GOV-02 z weryfikacją ponownego użycia PID.
- SessionClient.Connect weryfikuje tożsamość klienta, odpowiedź PTY i wyjście B przed alokacją. Klient otrzymuje stan przez przekierowane potoki właściciela. Wynik dotyczy ciągłości w tym modelu. CpuLoad w trakcie alokacji prowadzi obliczenia, lecz nie wypisuje licznika aż do powrotu z callbacku. Można potwierdzić przyrost pomiędzy obserwacjami, bez gwarancji stałego postępu w każdym podoknie.
- audit.py porównuje wynik z summary, a run.py może zakończyć się kodem zero także przy nierozstrzygniętej korelacji. Wymagać osobno poprawnej próby startu, kontroli, trzech sesji z kompletem wyników i niezależnej kontroli surowych danych. Historyczny FAIL nadal raportować osobno.
