# IT-0011C · próba bazowa dwóch okien Native AOT

19 grudnia 2026. `tools/r02/two_windows.py` na `artifacts/IT-0011B/lab` zwrócił kod 0. Pierwsze okno (`AL.Desktop.exe`, PID 20988) utworzyło sesję z prawem pisania. Drugie (`AL.Desktop.Next.exe`, PID 27232) przejęło tę samą sesję. Pierwsze okno odebrało kolejne dane jako obserwator bez prawa pisania. Właściciel (PID 19604) i powłoka (PID 24876) zachowali tożsamość w obu klientach. Skrypt potwierdził wyjście obu procesów po sprzątaniu.

| Obserwacja | Prawo pisania | Epoka | Licznik | Offset |
|---|---|---:|---:|---:|
| Pierwsze okno przed przejęciem | tak | 1 | 3 | 517 |
| Pierwsze okno po przejęciu | nie | 2 | 6 | 542 |
| Drugie okno po przejęciu | tak | 2 | 9 | 663 |

Wspólna sesja `8ebb0894-3582-47fc-b954-714c342cc28b`, generacja `d93d3304-4c29-47aa-aa37-8d0a4c6415ce`. Surowe raporty `first.json`, `first.json.observer.json`, `second.json` oraz inwentarz EXE w `result.json` są w `%TEMP%\AL-B4-TwoWindows-162ef215-9312-461e-8c3d-ee0e97bae70a`. [Skrypt próby](../../../tools/r02/two_windows.py).

```powershell
$out = Join-Path $env:TEMP ('AL-B4-TwoWindows-' + [guid]::NewGuid())
rtk proxy python -B tools/r02/two_windows.py artifacts/IT-0011B/lab "$out"
```

## Rozszerzenie dla C3/C4

- Wykorzystać zdarzenia Avalonia i pomocniki `PreviewProbe`, aby utworzyć trzy zakładki A, B i C w pierwszym oknie. Dla każdej zapisać UUID sesji, epokę, PID, unikalną odpowiedź fixture i odczytany rozmiar PTY. Po każdej zmianie oczekiwać na konkretną sesję i ramkę z właściwym znacznikiem. Drugiemu oknu przekazać UUID A, tak jak obecny skrypt przekazuje identyfikator sesji.
- W osobnym scenariuszu A→B→A przytrzymać zakończenie odczytu schowka oraz oczekujące operacje zapisu i zmiany rozmiaru za kontrolowanymi barierami. Zapisać numer aktywacji oprócz UUID i epoki, ponieważ powrót do A może zachować oba identyfikatory. Zwolnić bariery dopiero po powrocie i porównać odpowiedzi fixture oraz wymiary obu PTY. Sprawdzić brak starego znacznika i zmiany rozmiaru wywołanej starą aktywacją. Nowe operacje na aktualnej aktywacji A mają zadziałać dokładnie raz. Do kontroli kolejki używać sygnałów o dotarciu do bariery zamiast opóźnień zegarowych.
- Odłączyć C bez przełączania aktywnej A. Operacja powinna wskazać UUID C, a obecna ścieżka przycisku zamykania obsługuje aktywną kartę. Potwierdzić usunięcie tylko C z paska, zachowanie jej sesji po stronie właściciela, brak zmiany aktywnego UUID i epoki A oraz poprawne wejście do A. Ponownie dołączyć C i potwierdzić ten sam PID powłoki.
- Przejęcie A w drugim oknie zweryfikować podczas pozostawienia B i C w pasku pierwszego okna. Sprawdzić dokładnie jeden przyrost epoki A, ciągłość ramki obserwatora i odpowiedź wyłącznie na wejście aktualnego piszącego. Zweryfikować, że B i C zachowują własne sesje i prawo pisania.

Obecna próba dwóch okien pokrywa jedną sesję. `PreviewProbe` obejmuje dwie karty, aktywne odłączenie i niezależne połączenie obserwatora podczas zmiany motywu. Trzy karty, kolejka A→B→A i odłączenie nieaktywnej karty pozostają OPEN. [Kod próby interfejsu](../../../src/AL.Desktop/PreviewProbe.cs) · [Operacje sesji](../../../src/AL.Desktop/SessionController.cs) · [Budowa paska kart](../../../src/AL.Desktop/TerminalWindow.Layout.cs).
