# Niezależna recenzja group-01

**Potwierdzam PASS prospektywnej próby v2 na badanym hoście i FAIL warunku historycznego w 6/6 odmów.** [Plan](../group-commit/plan.md) i [doprecyzowanie](../group-commit/addendum.md) należą do 30 wejść o zgodnych SHA-256. [Przeliczenie](group.py) wykorzystuje surowe JSON, Base64 ConPTY, pakiety i pliki exit. Bez importów klasyfikatora autora, uruchamiania programu i odtwarzania binariów. Polecenie z katalogu AL wymaga zwykłego Pythona z aktywnymi asercjami.

```powershell
rtk proxy python -B docs/evidence/IT-0008C/review/group.py
```

Wynik obejmuje 322 granice operacji. Kolumny skryptu podają sesję, liczbę przyznanych bloków, zmianę commit rodzica, maksymalne U na tych granicach i końcowy szczyt minus limit w bajtach.

- A przyrosło o 131 072–135 168 B, B o 33 689 600–33 759 232 B. Każda para dała 44 → 40 bloków po 8 MiB. Kontrole zakończyły 24/24 bez odmowy.
- U = P na 322/322 granicach. Maksimum U wyniosło 399 773 696 B przy L = 402 653 184 B. Każda odmowa spełniła U ≤ L < U + 8 MiB. Kod 1455, stan R → R i jeden pakiet 10 właściwego job i PID w oknie odpowiedzi wystąpiły razem 6/6. Szczyt przekroczył L o 4 919 296–5 509 120 B. Nie ustalam przyczyny wzrostu szczytu wewnątrz wywołania.
- Osiem zwolnień 416 MiB rezerwacji, odpowiedzi na z, par kodów 79 i pustych grup. Ponowny odczyt dotyczy danych z jednego hosta z odziedziczonym job. Zgodność U i P nie dowodzi niezależności źródeł jądra. Klasa 28 wymaga kalibracji na każdym nowym środowisku.

## Przed integracją z SESS-01

1. [GroupTrial](../../../../spikes/AL.GroupCommitProbe/GroupTrial.cs) trzyma ConPTY i Job Object w procesie pomiarowym. [ChildSession](../../../../spikes/AL.JobEventsProbe/ChildSession.cs) po odzyskaniu odpowiedzi usypia do stop, ma też bezwarunkowy timer 30 s. W próbie ciągłości utrzymać właściciela niezależnie od klienta, zmierzyć postęp i nowe wejście po ponownym podłączeniu na tych samych uchwytach. Uzgodnić timery z całym oknem przed próbą.
2. Jawny blok stop i odczyt exitów zaczyna się dopiero po uzyskaniu uchwytu potomka. Awarie wcześniej polegają na zwolnieniu uchwytów i kill-on-close. Przy wstrzykiwaniu zerwania klienta uwzględnić etap startu i potwierdzić pustą grupę również po błędzie. Nie utożsamiać kodu 0 z potwierdzeniem progów.
3. [AllocationTrace](../../../../spikes/AL.GroupCommitProbe/AllocationTrace.cs) przypisuje odpowiedź do kolejnego komunikatu EV w surowym buforze. Powtórne narysowanie ekranu przy resize lub powrocie klienta może powtórzyć wcześniejsze wiersze. W próbie łączonej oddzielić potwierdzenia po numerze kroku od odtwarzania obrazu, zachować kolejność i zrzut bajtów. W tych ośmiu próbach zgodność strumienia była pełna.
