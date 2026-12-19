# IT-0010B · P4 · Niezależne powtórzenie przepływu b6

Uruchomiłem po jednym przebiegu `--flow` na istniejących plikach wykonywalnych b6 na Windows x64, kolejno managed i Native AOT. Oba wyszły z kodem 0. Nie wykonywałem kompilacji, pełnych testów ani prób na potokach. Python uruchomił oba procesy i zapisał ich wyjście. Równoważne polecenia względem katalogu artefaktów `IterationB/runtime`:

```powershell
rtk proxy ./b6-unit/bin/AL.Runtime.Tests/release/AL.Runtime.Tests.exe --flow
rtk proxy ./testaot-b6/publish/AL.Runtime.Tests/release_win-x64/AL.Runtime.Tests.exe --flow
```

W każdej publikacji odtworzono 3 generacje po 5 fal, 330 skorelowanych odpowiedzi, 135 wykonanych pomiarów, 120 jawnych odmów i 75 poprawnych statusów. Każda fala zaczyna od 16 żądań pomiaru, z których osiem otrzymuje odmowę. Cztery statusy przechodzą przy zablokowanym handlerze i ośmiu zajętych miejscach. Po zwolnieniu liczba i zawartość efektów odpowiadają ośmiu zaakceptowanym żądaniom. Dodatkowy pomiar zmienia stan modułu, status działa, a licznik aktywnych prac wynosi zero. Czasy czterech statusów w śladzie są liczone od początku fali i zawierają zaplanowane przerwy. Najdłuższe raportowane opróżnienie wyniosło 14 ms managed i poniżej rozdzielczości zapisu 1 ms w Native AOT.

| Tryb | SHA-256 EXE | SHA-256 śladu |
|---|---|---|
| Managed | `ba3bf6f7a088cf6fee390dc6e482a584283203a94e341290807e645923de9bed` | `284561650eb554778c333f3508e87ca84bfcbc68474c22aa1dad8d29f0aa9f38` |
| Native AOT | `63f2c731ea9b6216d7124c3da4af428d7889b21d48d6bb3fd04b1b7dbc711f6f` | `d87d6e3dd72f2b56d2ad7774ed733b9ce28b497f6963c61512cea7eee596d1d8` |

Surowe wyniki [managed](repeat-flow-managed.log) i [Native AOT](repeat-flow-aot.log). Skróty bibliotek managed:

| Biblioteka | SHA-256 |
|---|---|
| AL.Runtime.Tests.dll | `b116a50efd2dcb50dceb86b849ec01480a83ee43945b4e03f7365665f371bb6e` |
| AL.Runtime.dll | `92e4e0405c4f8fcc119d320c07b992c7239e36d22b0e91240c30a127b6fa4a82` |
| AL.Contracts.dll | `b0dd574452130d538710bfa732972507b0f8bd3ea7264597476c13546f7d9f2a` |
| Abstractions.dll | `9dc976c11bacb597269ace0b0189b8d759f5595c1a72154de3a0b7c3fee6976f` |
| Microsoft.Extensions.DependencyInjection.Abstractions.dll | `7c97c4463fe0fc11d1f22f4d160b2bd2288981adf1de2717a6ff3fb993ddf294` |

## Ocena IPC-01 według §14

- **Odmowa nadmiaru i dostęp do statusu w trakcie pracy.** `--flow` przechodzi przez BrokerSession, rzeczywistą kolejkę i moduł pomiarowy. Potwierdza jawne odmowy na poziomie kolejki i pracę statusu podczas zajętości dyspozytora. Funkcja testowa przekazuje bezpośrednio tożsamość oraz obiekt żądania. Badanie pomija nasłuch PipeListener, odczyt ramki i wybór właściciela.
- **Limit połączeń i cykl życia.** PipeListener zbiera zakończonych klientów przed przekazaniem zakończonego accept do ConnectionBudget. Jeden oczekujący accept jest tworzony wyłącznie przy dostępnym miejscu. Zamykanie anuluje accept, zamyka jego uchwyt, a następnie czeka na śledzone zadania. BudgetModel używa tej samej klasy do 30 symulowanych fal z wirtualnymi zakończeniami. Symulacja sprawdza rachunek miejsc i odzyskanie dostępności modelu przy różnych rozkładach zakończeń. Wynik 4000 ms wynika z założonego harmonogramu czasu w modelu.
- **Niezależność kanałów i niekooperujący handler.** Zapis pełnych testów b6 zawiera rzeczywiste próby statusu przy 16 częściowych połączeniach oraz przy zajętej kolejce pomiarowej. Przy 16 + 4 pojedyncza próba zgłasza `owner_busy`, a oba kanały wracają w tej samej generacji po 4071 ms. Osobny przypadek potwierdza zajęcie miejsca przez niekooperujący handler po czasie klienta. W powtórce `--flow` bariera zwalniana jest przed terminem żądań i pokrywa inną własność. [Zapis pełnych testów b6](../build/b6-unit.log)
- **Granica wnioskowania.** Porównanie ABBA obejmuje poprawne wywołania b4 i b5 z klientem procesowym. Wyniki opisują opóźnienie i stan właścicieli dla badanego ruchu. Powtórka b6 nie pokrywa wielofalowej próby na rzeczywistych potokach z częściowymi ramkami, limitu powrotu po każdej takiej fali ani porównania b4–b6 pod tym samym obciążeniem. Te punkty pozostają otwarte w rozszerzonej bramce R01. [Porównanie serii](../series/results.md)
