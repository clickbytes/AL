# IT-0012C · historia i próba promptu

19 grudnia 2026. H1 i H2 zaliczone w zakresie lokalnego edytora poleceń. Każde okno przechowuje do 50 udanych odczytów i zapisów w pamięci. Wpisy odnoszące się do widoku są sugerowane tylko w swojej zakładce. Wejście PTY, błędna składnia i dowolny tekst nie trafiają do historii. Akcje pozostają poza historią, ponieważ część z nich może się zakończyć anulowaniem.

Test modelu potwierdził kolejność, limit, czyszczenie, oddzielność okien i odrzucenie danych spoza rejestru. W teście Avalonia Headless strzałki przywracały wpisy lub szkic bez efektu. W próbie Native AOT `--preview` wpis po operacji został przywołany, Execute pozostawał wyłączony, a Clear history potwierdził czyszczenie. [Paczka i manifest](../IT-0013/results.md).

H3 sprawdzono na przejściowych konfiguracjach dla PowerShell 7, Windows PowerShell i CMD. Marker był sygnałem prezentacji. Domyślne zachowanie zachowuje natywny prompt oraz ręczne przełączenie Terminal ↔ Commands. [Wynik H3](prompt.md). Natywne zdarzenia IME i opcjonalne rozpoznawanie markera w surowym ConPTY pozostają otwarte.
