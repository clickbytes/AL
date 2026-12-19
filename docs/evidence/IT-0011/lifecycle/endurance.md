# P9 · powrót po długim odłączeniu

18 grudnia 2026 UTC. [Progi przed próbą](endurance-plan.md) · [kontrola bez ruchu](quiet-plan.md) · [krótkie scenariusze i role](short.md) · [odtworzenie danych](../../../../tools/r02/verify_endurance.py).

Właściciel uruchomiony przed klientem. W czasie odłączenia sonda obserwuje procesy z zewnątrz, bez dodatkowych połączeń z sesją. Próbkowanie co 10 s z ostatnim pomiarem w chwili powrotu. Mediany piętnastominutowe i pięciominutowe obejmują przedziały domknięte z lewej. MiB oznacza pamięć prywatną samego właściciela. Offset obejmuje bajty i zdarzenia zmiany rozmiaru. Przy powrocie klient pobiera całą migawkę od −1. [Próba okna](../integration/window-recovery/README.md) sprawdza dodatkowo żądanie z wcześniejszym offsetem i komunikat o luce.

## 90 minut po awarii okna · RC02

Wersja pomocnicza sprzed zmian w RC06. [Przed](rc02-crash-endurance/first.json) i [po](rc02-crash-endurance/return.json) zgadzają się generacja, sesja, PID i czas startu właściciela oraz powłoki. Wymuszone zakończenie pierwszego okna, potem 5400 s bez GUI, epoka 1 → 3, licznik 3 → 17 680, offset 556 → 201 688. Wzrost licznika 17 677 przy wymaganym 10 800. Po przejęciu uzyskano odpowiedź. [Zakończenie](rc02-crash-endurance/result.json) objęło powłokę, program, OpenConsole i właściciela. Starszy format nie zawiera osobnego CanWrite. Weryfikacja uprawnień jest ostrzejsza dla bieżącego kandydata.

[541 próbek](rc02-crash-endurance/absence.jsonl). Kolejne kwadranse w MiB 7,77 / 9,75 / 11,66 / 13,54 / 14,78 / 14,78. Uchwyty 216 / 216 / 216 / 216 / 212 / 212. Szczyty 14,78 MiB i 218 uchwytów. Zmiana median pięciominutowych +7,56 MiB i −2 uchwyty. Dwa ostatnie kwadranse zgodne, spełniony roboczy warunek stabilizacji dla tego przypadku.

## 60 minut przy zmianie klienta · RC06

[Przed odłączeniem](rc06-update-endurance/first.json) wersja klienta 0.2.0, [powrót](rc06-update-endurance/return.json) przez wcześniej dopuszczone 0.2.1 w tej samej instalacji. Właściciel 22916 i powłoka 26924 zachowały czasy startu. Generacja i ID sesji zgodne, epoka 1 → 3, CanWrite potwierdzone. Licznik 3 → 11 814, przyrost 11 811 przy wymaganym 7200. Offset 557 → 131 297, przyrost 130 740. Odpowiedź na nowe wejście i [zakończenie wszystkich czterech procesów](rc06-update-endurance/result.json). Właściciel pozostał ten sam. Próba dotyczy zgodnej zmiany klienta w laboratorium, bez instalatora.

[361 pomiarów](rc06-update-endurance/absence.jsonl). Mediany kwadransowe pamięci 8,11 / 10,09 / 11,97 / 13,85 MiB, po 220 uchwytów. Szczyty 14,81 MiB i 223 uchwyty. Pierwsze i ostatnie 5 min różnią się o +7,26 MiB oraz −3 uchwyty, poniżej alarmów +16 MiB i +16 uchwytów. **Stabilizacja pamięci RC06 pozostaje otwarta.** Zmiana ostatnich dwóch kwadransów +1,88 MiB przy wymaganym maksimum 1 MiB. Końcowy odcinek jest zbyt krótki do zastąpienia tego kryterium. Wynik RC02 po 90 minutach nie rozstrzyga zachowania RC06.

## 40 minut bez ruchu · ten sam plik właściciela RC06

[Utworzenie](rc06-quiet-long/create.json) i [powrót](rc06-quiet-long/resume.json) do CMD przy użyciu sondy bez okna. Przez 2400 s bez nowego wejścia i bez klienta offset wynosił 394 na obu granicach przerwy. Zgodne identyfikatory i czasy procesów, wzrost epoki, nowa odpowiedź do 602 oraz [wyjście obu procesów](rc06-quiet-long.log). [241 pomiarów](rc06-quiet-long/absence.jsonl), maksimum 10,55 MiB i 226 uchwytów.

| Mediany pięciominutowe od chwili odłączenia | 0–5 | 5–10 | 10–15 | 15–20 | 20–25 | 25–30 | 30–35 | 35–40 | Zmiana |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Licznik, MiB | 7,55 | 8,11 | 8,84 | 9,47 | 10,09 | 10,72 | 11,35 | 11,97 | +4,42 |
| Cisza, MiB | 6,42 | 6,81 | 7,38 | 7,94 | 8,61 | 9,17 | 9,70 | 10,23 | +3,82 |
| Licznik, uchwyty | 218 | 219 | 220 | 220 | 220 | 220 | 220 | 220 | +2 |
| Cisza, uchwyty | 221 | 222 | 223 | 223 | 223 | 223 | 223 | 223 | +2 |

[Obliczenia](endurance.json). Wzrost przy ciszy stanowi 86,3% wzrostu z licznikiem. Sesje zaczęły się w różnych chwilach i nakładały przez około 40 min. Porównanie dotyczy wieku sesji. Przekroczony próg 50% uzasadnia [badanie alokacji podczas sprzątania](reap.md). Wyniki pokazują koszt cyklicznej obsługi także bez ruchu VT. Nie pozwalają przypisać całej zmiany do jednego mechanizmu ani wykluczyć wycieku. Powtórzyć odłączenie przez co najmniej 90 minut na kandydacie z poprawką i w wersji kontrolnej.
