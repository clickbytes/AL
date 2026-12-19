# CPU, pamięć i powrót klienta w tej samej sesji

2026-12-18. **Próba łączona przeszła kryteria SESS-01, GOV-01 dla 5% i GOV-03 v2 w trzech sesjach.** Próg historyczny szczytu przekroczono w trzech z trzech odmów. [Metoda zarejestrowana przed próbą](plan.md), [zmiana walidatora](revision.md), [ADR pomiaru](../../../adr/GOV03.md), [wyniki](combined-01/summary.json), [odtworzenie](reproduce.md). Dane zebrano po zakończeniu pomiarów transportu i przed uruchomieniem długiej sesji.

| Próba | Średnia CPU | Bloki 8 MiB | U po ostatnim sukcesie, B | Zmiana U przy odmowie, B | PeakJobMemoryUsed, B |
|---|---:|---:|---:|---:|---:|
| [Kontrola](combined-01/01-control.json) | 4,789% | 24 | 232 030 208 | brak odmowy | 232 030 208 |
| [02](combined-01/02-limit.json) | 4,610% | 44 | 399 523 840 | +16 384 | 407 912 448 |
| [03](combined-01/03-limit.json) | 4,633% | 44 | 399 679 488 | 0 | 408 068 096 |
| [04](combined-01/04-limit.json) | 4,510% | 44 | 399 917 056 | 0 | 408 305 664 |

Po utracie klienta B potomek dostał odmowę na 45. żądaniu. Przed każdą odmową następny blok przekroczyłby limit 402 653 184 B. Błąd 1455, właściwy pakiet portu, stan R → R badanego bloku i brak przyrostu przyznanych stron w całej rezerwacji są zgodne. Po zwolnieniu zakresu zaobserwowano postęp oraz odpowiedź na nowe wejście C, bez zmiany tożsamości drzewa. Jawny stop zakończył oba procesy kodem 79 i opróżnił grupę.

**Ścisła prognoza zerowego przyrostu U sprawdziła się w 2/3 przypadków.** W próbie 02 PrivateUsage potomka wzrosło z 376 078 336 do 376 094 720 B. Rodzic pozostał na 23 445 504 B. Suma zgadzała się z U. Badany zakres pozostał na 369 098 752 B, wszystkie jego strony rozliczono. Nie ustaliliśmy źródła dodatkowych 16 KiB poza tym zakresem. Zmiana U i P jest mniejsza od ustalonego wcześniej progu 1 MiB w planie przy kalibracji. Obowiązuje osobny warunek zerowego przekroczenia granicy bieżącego użycia. Nie zastosowano żadnej korekcji do szczytu.

[Awaria startowa](combined-01/00-startup-stop.json) nastąpiła po przypisaniu, przed wznowieniem. Nie uruchomiono obciążenia i nie pozostawiono procesów. [Odmowa przypisania](../../IT-0004/al/containment.md) to oddzielna próba z ograniczonym prawem do uchwytu.

Wynik dotyczy tej wersji Windows i kontrolowanych programów. Próbki CPU zebrano w ustalonym oknie w tym samym drzewie przed odłączaniem. Nie dowodzą limitu w każdym krótszym przedziale. Wymuszone zamknięcie dotyczy klienta. Po utracie właściciela polityka kill-on-close kończy pracę. Nie ma gwarancji odtworzenia procesów po restarcie.
