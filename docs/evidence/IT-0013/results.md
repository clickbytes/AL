# IT-0013 · adapter Windows i operacje zasobów

19 grudnia 2026 · GOV2–GOV3 i lokalna część GOV4. [Model księgowy GOV1](admission.md).

| Próba | Wynik |
|---|---|
| Odczyt adaptera Windows | PASS. Lokalny job 500 punktów bazowych CPU, 384 MiB commit i 2 procesy. Liczniki pracy pochodzą z zapytań do job. Ograniczenia nadrzędne pozostają Unknown. |
| Aktualizacja adaptera | PASS. CMD 500 → 350 → 500. Sąsiedni PowerShell pozostał na 500. Zapis żądanej wartości następuje po sukcesie operacji native. |
| Uprawnienia i walidacja IPC | PASS. Brak podłączenia blokuje odczyt. Obserwator może odczytywać, a modyfikacja wymaga aktualnego prawa i epoki. 501 i niedozwolony zapis liczby są odrzucane. |
| ALC, obciążenie i odłączenie | PASS na Native AOT. Fixture uruchomił obciążenie. ALC ustawił i odczytał 350. Obserwator nie zmienił limitu. Snapshot po odłączeniu nadal wskazał 350. Po ponownym podłączeniu kontroler przywrócił 500. |
| Rezerwacja w hoście | `AL.Resources` współdzielone przez runtime i host. Host rezerwuje pełny budżet przed startem i zwalnia po sprzątnięciu. Jedna domena z zachowaniem ośmiu sesji. Zmiana limitu CPU pozostaje w przyjętym budżecie. Paczka końcowa sprawdza ewidencję w tych samych scenariuszach. |

Paczka `artifacts/IT-0013/app` · [manifest](app.json) · [syntetyczne piksele](self.json) · [żywe powłoki](live.json) · [render okna po próbie](workspace.png). Próba `--preview` w lab uruchamia scenariusz na programowo generowanych zdarzeniach. Starsze operacje IPC zachowują kształt odpowiedzi. Wynik Resources pojawia się wyłącznie w odpowiedzi na nową operację. Dla starszego hosta odczyt wyświetla Unsupported.

Odczyt lokalnego limitu nie ustala rzeczywistej przepustowości ani stanu nadrzędnego grupy. Pomiar zmian pod wieloma nasycającymi sesjami, pełny pomiar opóźnień i polityka wielu domen pozostają otwarte. Limit GPU i WSL jest jawnie nieobsługiwany. Aktualny rejestr ma osiem operacji, a wcześniejszy eksperyment R2 dotyczy pierwotnych sześciu.


Paczka końcowa `artifacts/IT-0013-admission/app` przeszła self-test, probe, preview i Vim. Preview potwierdził też rzeczywiste okno inspektora z lokalnym 500 bp i Unknown dla limitu nadrzędnego. [Manifest końcowy](admission-aot/app.json) · [Piksele](admission-aot/self.json) · [Powłoki](admission-aot/live.json) · [Okno](admission-aot/workspace.png).


## Dwie domeny i wspólna pula

W `artifacts/IT-0013-domains` host obsługuje `local` i `background` ze wspólną pulą ośmiu sesji. Pula rezerwuje limit CPU, commit i procesów dla każdej sesji. Domeny są grupami ewidencji przyjęć, a każdy proces nadal działa w swoim Windows Job. `background` zaczyna z limitem czterech sesji. Klient bez wyboru domeny nadal używa `local`.

Test hosta potwierdził cztery sesje w każdej domenie, odmowę po wyczerpaniu puli root i ponowne użycie miejsca. Próba AOT wybrała `background` przez GUI, zobaczyła dwa przydziały w tej domenie i jeden w `local`, zmieniła limit 4 → 2 → 4, odrzuciła limit 1 przy dwóch rezerwacjach i odrzuciła zmianę sąsiedniej domeny. [Manifest](domains-aot/app.json) · [Test CLI](domains-aot/live.json) · [render okna](domains-aot/workspace.png).

[Pomiar pod obciążeniem](multiload.md) wykazał spadek wykorzystania z 1,6269 do 1,0633 rdzenia logicznego dla jednej sesji w każdej domenie podczas zmiany limitu per job z 500 do 350. Po sprzątnięciu root i obie domeny wskazały zero rezerwacji. Pełny pomiar opóźnień GUI pod równoległym obciążeniem, izolacja wielu grup na poziomie hierarchii OS i host Linux pozostają otwarte. Weryfikacja lokalnego GOV4 umożliwia rozpoczęcie W1.
