# Decyzja o bramce AL/R00

**PASS dla wykonalności na badanej konfiguracji Windows x64.** 2026-12-18, 15:25 UTC. Po odtworzeniu wyników zezwalam na IT-0009 w AL/R01. Wymagań [§13](../../../START.MD) nie rozszerzamy na gotowość produktu. Nie zamykamy SG06 ani R01.

| Wymaganie R00 | Dowód i zakres |
|---|---|
| 1. Punkt odniesienia | [Osobny checkout i testy](../IT-0001/results.md) ModuleApps 0.3.0, commit 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e. |
| 2. Publikacja AOT | [Managed i Native AOT](../IT-0002/al/results.md), statyczne kontrakty Abstractions, query i event, kolejka i generowany JSON. [Sandbox](../IT-0008B/aot/results.md) potwierdził uruchomienie tego samego EXE z typowaną operacją i odrzucenie nieprawidłowego rozmiaru bez współdzielonego .NET. |
| 3. ConPTY i VT | [PowerShell i TUI](../IT-0003/results.md), [porównanie zależności](../IT-0003/vt-comparison.md), [powtórka](../IT-0008/al/attempt-02/pty.json) i [ograniczenia Core](../IT-0008/vt/results.md). |
| 4. To samo drzewo | [Połączona próba](combined/results.md), [niezależny odczyt](review/combined-final.md), [ponowienie przeliczenia](review/combined-final.log). SESS-01, GOV-01, GOV-02 i GOV-03 v2. [Poprzednie pomiary CPU 5% i 15%](../IT-0008/al/results.md) i [odmowa przypisania](../IT-0004/al/containment.md). Sześć przypadków naturalnego ponownego użycia PID w dwóch porównaniach. |
| 5. IPC | [Porównanie transportów](../IT-0006/results.md), [test resize, anulowania i nasycenia](../IT-0008B/ipc/results.md) i [24 pomiary transportu](stream/matrix-summary.json). Kontrola w kanale oddzielonym od danych. |
| 6. Kierunek | [ADR R00](../../adr/R00.md), [metoda oceny GOV-03](../../adr/GOV03.md). Utrzymać granicę właściciela, kompozycję statyczną i osobny adapter terminala. |

## Ocena i ograniczenia

- Dla GOV-03 stosujemy [wcześniej zarejestrowany warunek zachowania](combined/plan.md). Windows odmówił przekraczającego limit commit, każda odmowa pozostawiła badany blok zarezerwowany, cały zakres bez nowych stron, co potwierdzają też klucz grupy i PID na porcie. Kontrola poniżej limitu przeszła. [Osobna próba dwóch procesów](group-commit/results.md) wykazała współdzielenie puli. Test łączony przeszedł na wszystkich wymaganych obserwacjach. Zmiana U poza zakresem o 16 KiB w jednym z trzech przypadków obala ścisłą prognozę zerowego przyrostu U, zachowuje próg kalibracji. **Pierwotna ocena szczytu pozostaje FAIL**, także w 3/3 nowych odmów. Nie twierdzimy, że szczyt nie przekracza limitu ani że znamy każdy chwilowy stan jądra. Brak przenośnej gwarancji odczytu klasy 28.
- GOV-02 obejmuje start fail-closed, zakończenie drzewa i odrzucenie historycznej referencji na trzymanym uchwycie. Ochrony nie badano w dowolnej hierarchii nadrzędnych grup. SESS-01 dotyczy żywego właściciela i pracy sterowanych programów. Awaria właściciela kończy drzewo. Dodatkowy test długiej retencji trwa w chwili decyzji i nie jest podstawą PASS.
- IPC i VT pozostają prototypami. Nie ma jeszcze produkcyjnej autoryzacji klientów, gotowego renderera ani ogólnej obsługi odtwarzania aplikacji. Skalowanie dotyczy strumieni syntetycznych. Projekt graficzny zostaje na właściwym etapie roadmapy.
- Zasada ponownej oceny obowiązuje przy zmianie platformy, kontraktów lub falsyfikacji dowodu. W takim przypadku wstrzymać zależne prace i podać konkretną naruszoną przesłankę. Kontrola [archiwum IT-0008](review/archive.log) nadal odtwarza jego ówczesne OPEN i FAIL. Nowe próby są oddzielnymi zapisami.
