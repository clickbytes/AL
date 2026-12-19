# IT-0011 · anulowanie wejścia ConPTY

Wejście używa lokalnej pary potoków utworzonej w procesie właściciela. Nazwa pary jest losowa, serwer ma jedną instancję i ograniczenie `CurrentUserOnly`, a oba końce są sprawdzane względem PID właściciela przed utworzeniem ConPTY. Strona zapisująca wykonuje asynchroniczne operacje Windows. ConPTY otrzymuje synchroniczny uchwyt strony odczytującej. Weryfikacja przypiętego pakietu ConPTY pozostała w ścieżce startu.

Anulowanie kończy oczekujący zapis i zwalnia blokadę wejścia. Nie zamyka potoku, ConPTY ani Job Object. Jeśli system zdążył przyjąć część danych, jej przyjęcie nie zostaje cofnięte. Jawne zamknięcie sesji anuluje oczekujący zapis przed zwolnieniem uchwytów. `DrainFailed` pozwala właścicielowi rozpoznać awarię czytnika. Odczyt stanu, zapis, zmiana rozmiaru i zakończenie sesji ujawniają błąd drenażu. Zamknięcie zwalnia zasoby również wtedy, gdy oczekiwanie na drenaż zgłosi wyjątek.

## Sprawdzenie

Test lokalnej pary bez konsumenta rozpoczął zapis 1 MiB i potwierdził, że po 100 ms nadal oczekiwał. Anulowanie zakończyło go w granicy 5 s i oba końce pozostały połączone. Próba nie używała gniazda IPC brokera ani żywej powłoki jako konsumenta obciążenia. Osobny przebieg z rzeczywistym ConPTY sprawdził normalne wejście, Ctrl+C, jawne zamknięcie i sprzątanie po awarii właściciela. Awaria samego drenażu nie była wstrzykiwana.

```powershell
rtk proxy dotnet run -c Release --project tests/Unit/AL.Terminal.Tests "-p:CorePath=$core"
```

```text
PASS fragmented VT, UTF-8, RGB, wide cells, modes, history, short replay and change-entry limit
PASS pending async input cancels without closing either endpoint
PASS isolated shells and resize 299->300, history 100, gap at 309314
PASS Ctrl+C interrupts the loop and the shell accepts fresh input
PASS disposing CMD ends its process while PowerShell stays alive
PASS owner crash ends the confirmed live shell and its descendant
```
