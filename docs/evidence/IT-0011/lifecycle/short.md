# K8, K9, T9, P9 · sesje na RC06

18 grudnia 2026 UTC, koordynator po [przeglądzie](../review/resolution.md). [Pakiet testowy](../build/rc06/lab.json) ma identyczny program okna i właściciela jak [app](../build/rc06/app.json). Do testu aktualizacji dołożono 0.2.1 obok 0.2.0 i dopuszczono oba skróty. Każdy przebieg używa oddzielnego GUID oraz świeżych procesów. [Powtórne obliczenie](../review/replay-rc06.log) sprawdza spójność zapisanych danych. Czas braku GUI pochodzi z zegara monotonicznego, PID są powiązane z czasami startu oraz otwartymi uchwytami.

| Próba | Oczekiwanie i wynik |
|---|---|
| [Zamknięcie](rc06-normal-01/result.json), [awaria okna](rc06-crash-01/result.json), [zmiana klienta](rc06-update-01/result.json) | W każdej próbie po 6 s licznik wzrósł o 21. Te same GUID, identyczny właściciel i proces powłoki. Klient powracający potwierdził ruch, przejął prawo i sprawdził nową odpowiedź. Po zakończeniu potwierdzono koniec CMD, obciążenia, OpenConsole i wygaśnięcie właściciela. |
| [Utrata właściciela](rc06-owner-01/result.json) | Drzewo zakończone. Po uruchomieniu nowej generacji lista jest pusta. Brak przypisania dawnego procesu do nowej sesji. |
| [Dwa okna](rc06-pair/result.json) | Jednocześnie działające procesy GUI. Pierwszy [potwierdził utratę prawa](rc06-pair/first.json.observer.json) przy epoce 2 i liczniku 6. [Drugi](rc06-pair/second.json) widział tę samą sesję oraz powłokę, epokę 2, prawo pisania i licznik 10. |
| [Wcześniejszy host q07](rc06-from-q07/result.json) | Nowy klient użył read po odmowie follow. Ta próba dotyczy zgodności z wcześniejszym hostem laboratoryjnym, osobno od pełnej aktualizacji w RC06. |
| [Trzy połączenia](../integration/rc06-ownership-01.log) | 8 wyścigów, 8 zwycięzców, 8 odmów drugiego przejęcia, 48 odmów operacji ze starą epoką, 3 odmowy obserwatora i 2 po odłączeniu. Licznik 8, jeden sprawdzony resize i potwierdzony koniec procesu potomnego. |
| [Kanały](../integration/rc06-channels-01.log) i [odmowy](../integration/rc06-admission-01.log) | Sprawdzono numer wersji, generację, klienta, kierunek poleceń, zamknięcie samych danych i ponowne przejęcie. Osobno klient bez wpisu, inny skrót, brak OpenConsole i próba pozytywna. |

[Aktywacja i wygaśnięcie](activation.md) są mierzone osobno od prób odłączenia z aktywną sesją. Przypadki P9 uruchamiają właściciela jawnie przed klientem. Dwuokienny test używa rzeczywistych klientów i programowego sterowania widokiem. Nie ma automatyzacji klawiatury systemowej ani potwierdzenia fizycznego naciśnięcia klawisza.

## Dwie ścieżki instalacji

[Plan](isolation-plan.md) · [osiem par](rc06-isolation.log) · [skrypt](../../../../tools/r02/isolation.py). Oba katalogi zawierały spacje i znaki Unicode. Przy 8 wspólnych identyfikatorach instancji potwierdzono 16 różnych generacji. W parach [1](rc06-isolation/01/right/result.json), [3](rc06-isolation/03/left/result.json), [5](rc06-isolation/05/right/result.json) i [7](rc06-isolation/07/left/result.json) awaria jednego właściciela nastąpiła pomiędzy odłączeniem i powrotem do drugiej instalacji. Wzrost licznika w tej drugiej wynosił odpowiednio 34, 34, 34 i 35. Cztery pozostałe pary sprawdziły równoległą awarię GUI i zwykłe odłączenie drugiego okna. Wzrost od 21 do 22. Wszystkie przebiegi potwierdziły zakończenie odpowiednich drzew.
