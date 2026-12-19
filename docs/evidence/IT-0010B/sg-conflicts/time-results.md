# S4 · początek terminu rezerwacji

[Założenia](time-plan.md) · [Próbki i skróty](time.json) · [Zbieranie próbek](../../../../tools/SoftwareGraph/measure_reservation.py) · [Testy](../sg-integrated-02.log)

Trzy próby na każdy wariant i rozmiar historii na tej samej maszynie. Czasy w ms, mediany. W tle działały też testy AL. Zestaw dotyczy jednej maszyny i syntetycznych, zakończonych zadań. Różnice rzędu pojedynczych milisekund nie są rozstrzygające.

| Rekordy historii | Czas od nadania przed zmianą | Po zmianie | Całe wywołanie przed | Po zmianie |
|---:|---:|---:|---:|---:|
| 0 | 61,74 | 16,70 | 111,03 | 117,34 |
| 100 | 65,21 | 15,26 | 109,81 | 123,39 |
| 1000 | 170,95 | 17,10 | 230,88 | 229,47 |

Wynik zgodny z przewidywaniem. Przy 1000 rekordach w typowej próbie klient z sekundowym terminem otrzymywał jeszcze około 983 ms zamiast 829 ms. Rozpoczynanie odliczania po kontroli plików ogranicza utratę dostępnego czasu. Skany nadal wymagają odczytu całej historii. Nowa kontrola blokuje wspólny zakres z wpisem o początku w przyszłości i dopuszcza rozłączny. Wszystkie 91 testów w 11 zestawach zakończone poprawnie, w tym 5 w verify_conflicts.py oraz 13 w verify_recursive.py. Potrzeba odrębnej decyzji dla SG06 pozostaje.
