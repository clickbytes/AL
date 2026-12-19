# R00 — niezależne przeliczenie combined-01

**Potwierdzam SESS-01, część 5% GOV-01 i GOV-03 v2 na badanym Windows x64 według [ADR](../../../adr/GOV03.md). Historyczny próg szczytu pozostaje FAIL w 3/3 odmów.** Dowód GOV-02 obejmuje też wcześniejsze sesje. Przed decyzją z [§13](../../../../START.MD) należy osobno uwzględnić publikację AOT z typowaną operacją i wcześniejsze porównanie progów CPU. Ten przegląd ich nie powtarza.

[Skrypt](combined-final.py) czyta [nagrania](../combined/combined-01/), kody wyjść i 38 wejść objętych manifestem. Sprawdza SHA-256, nie importuje walidatorów autorów i nie używa liczb z summary. Odtworzenie z katalogu AL odbywa się bez uruchamiania próby systemowej.

```powershell
rtk proxy python -B docs/evidence/IT-0008C/review/combined-final.py
```

| Sesja | Okno s | CPU średni / maks. odcinek % | Licznik po B → po z → po C | Bloki | U przed odmową lub po 24. sukcesie B | Szczyt − limit B |
|---|---:|---:|---|---:|---:|---:|
| 01 kontrola | 10,1969 | 4,7885 / 6,0935 | 255475 → 316657 → 326298 | 24 | 232 030 208 | −170 622 976 |
| 02 | 10,1900 | 4,6097 / 5,7887 | 231895 → 332690 → 342510 | 44 | 399 523 840 | +5 259 264 |
| 03 | 10,2022 | 4,6329 / 5,6195 | 234710 → 278053 → 298796 | 44 | 399 679 488 | +5 414 912 |
| 04 | 10,1765 | 4,5103 / 5,9830 | 228478 → 311186 → 328851 | 44 | 399 917 056 | +5 652 480 |

W każdej sesji 11 próbek po rozgrzewce ≥2 s. CPU to przyrost sumy czasów user i kernel grupy podzielony przez czas okna i 16 procesorów logicznych. Wszystkie średnie poniżej 7%. Pomiar poprzedza klientów. Podczas alokacji działały te same limity, lecz nie powtarzano pomiaru średniej.

W 4/4 sesjach potwierdziłem kolejność ACK-a, ACK-b, operacji pamięci, odpowiedzi z i ACK-c w bajtach PTY. B miał wymuszone wyjście niezerowe, A i C kod 0. Licznik rósł po każdym wyjściu. Klienci otrzymali tę samą generację 1, ID sesji i PID właściciela oraz drzewa w ramach przebiegu. Odczyty członkostwa i FILETIME pozostały zgodne. Po stop oba kody 79 i pusty job. Dowód dotyczy powrotu do żywego właściciela, bez jego restartu.

## Granica pamięci

U i P równe na 167 granicach operacji pamięci oraz 44 punktach sesji. Kalibracja i odczyty flagi 0x200 zgodne. Przy limicie 402 653 184 B każda 45. próba przekraczałaby budżet. Potwierdzone 1455, dokładnie jeden pakiet 10 właściwego job i PID w oknie po odpowiedzi, R → R, nadal 352 MiB zatwierdzonych w rezerwacji i 64 MiB niezajętych. Kontrola bez pakietu 10. Po zwolnieniu całość 416 MiB wolna.

**Odstępstwo od dosłownej prognozy zerowego wzrostu U.** W [02](../combined/combined-01/02-limit.json) przy odmowie U i P wzrosły o 16 384 B. PrivateUsage potomka wzrosło z 376 078 336 do 376 094 720 B. Rodzic pozostał na 23 445 504 B. Zapis nie wyjaśnia źródła tej różnicy. Mieści się ona w zarejestrowanym [warunku poniżej 1 MiB](../combined/plan.md). W 03 i 04 zmiana wyniosła zero. Stan badanego zakresu we wszystkich trzech próbach bez przyrostu. Odczyty nie rozstrzygają przebiegu wewnątrz wywołania. Zapas hosta sprawdza kod, w danych zachowano początkową wolną pamięć fizyczną, bez kolejnych wartości zapasu commit.

## GOV-02

- [00](../combined/combined-01/00-startup-stop.json) dowodzi sprzątania po udanym przypisaniu przed wznowieniem. Oczekiwany błąd, brak potomka i bajtów, rodzic zakończony kodem 79, grupa pusta.
- Rzeczywista odmowa przypisania wystąpiła w [IT-0004/01](../../IT-0004/al/containment-01.json) i [02](../../IT-0004/al/containment-02.json). Błąd 5, bez wznowienia, znacznika i potomka, exit 80, zero aktywnych. Identyczny skrót komendy w dodatniej kontroli ze znacznikiem.
- Potwierdziłem 4 rzeczywiste ponowne użycia PID w [pair-03](../../IT-0008B/ipc/pair-03/) i 2 w [packed-01](../../IT-0008B/ipc/packed-01/). Dla każdego zgodny skrót [historii](../../IT-0008B/pid/history.json), wcześniejszy PID i FILETIME oraz exit w źródle, odrzucona wcześniejsza para, przyjęta bieżąca, stop 79 i grupa pusta. Przykładowo PID 21324 łączy potomka IT-0004/01 z [08-flow](../../IT-0008B/ipc/packed-01/05-poll/08-flow.json). Sprawdzenie dotyczy ochrony operacji odczytu na utrzymywanym uchwycie. Współtworzyłem wcześniejszy komponent PidHistory, więc niezależność w tej części obejmuje przeliczenie zapisów.
