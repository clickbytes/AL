# IT-0008C/AL — wspólny limit pamięci, GOV-03 v2

**Prospektywna próba na tym hoście spełniła warunki v2. Pierwotne kryterium PeakJobMemoryUsed nadal daje FAIL. R00 pozostaje otwarte.** Osiem sesji od 14:40:06 UTC, 18 grudnia 2026. Jedna seria, bez poprawek i powtórek. [Plan](plan.md), [uzupełnienie po recenzji](addendum.md), [manifest i skróty](group-01/manifest.json), [wyniki obliczeń](group-01/summary.json), [kod](../../../../spikes/AL.GroupCommitProbe/).

W każdej z trzech par włączenie dodatkowego obszaru rodzica zmniejszyło liczbę udanych przydziałów potomka o cztery bloki, czyli 32 MiB. Różnice PrivateUsage rodzica B−A po rezerwacji i przy ostatnim sukcesie były identyczne i wyniosły kolejno 33 914 880, 33 460 224 i 33 353 728 B. W kontrolach różnica wyniosła 33 136 640 B. Różnice sumy obu procesów przy ostatnim sukcesie w parach limitowych wyniosły +262 144, −163 840 i −397 312 B. Wynik wspiera egzekwowanie limitu na poziomie grupy. Stały limit pojedynczego potomka nie tłumaczy takiej zmiany.

## Surowe obserwacje

Wartości pamięci w bajtach. Δ rodzica to zmiana pomiędzy znacznikami przed utworzeniem potomka. Kolumna U podaje wartość po ostatnim sukcesie. Pozostała taka sama po odmowie. Kolumna Peak to końcowy odczyt bez korekcji. Ostatnie kolumny dotyczą końcowego żądania commit.

| Sesja | Wariant | Δ rodzica | Bloki | U = P | Peak | Kod Win32 | Pakiety 10 |
|---|---|---:|---:|---:|---:|---:|---:|
| [01](group-01/01-A-control.json) | A kontrola | 131072 | 24 | 231481344 | 231481344 | 0 | 0 |
| [02](group-01/02-A-limit.json) | A | 131072 | 44 | 399511552 | 407900160 | 1455 | 1 |
| [03](group-01/03-B-limit.json) | B | 33759232 | 40 | 399773696 | 408162304 | 1455 | 1 |
| [04](group-01/04-B-limit.json) | B | 33689600 | 40 | 399450112 | 407838720 | 1455 | 1 |
| [05](group-01/05-A-limit.json) | A | 135168 | 44 | 399613952 | 408002560 | 1455 | 1 |
| [06](group-01/06-A-limit.json) | A | 131072 | 44 | 399581184 | 407969792 | 1455 | 1 |
| [07](group-01/07-B-limit.json) | B | 33759232 | 40 | 399183872 | 407572480 | 1455 | 1 |
| [08](group-01/08-B-control.json) | B kontrola | 33755136 | 24 | 264867840 | 264867840 | 0 | 0 |

- Wszystkie 354 odczyty ustawień zwróciły LimitFlags 8712 (0x2208, zawiera 0x200) i limit 402 653 184 B. Klasa 28 zwróciła za każdym razem 16 B. We wszystkich 322 obserwacjach operacji U−P wyniosło dokładnie 0 B, tak samo w 16 odczytach samego rodzica. W obrębie sesji PrivateUsage rodzica pozostawało stałe od rezerwacji potomka po zwolnienie. Ostatni sukces podniósł U i P o 8 404 992 B w każdej sesji. Po zwolnieniu spadły o liczbę zatwierdzonych bajtów powiększoną o 397 312–729 088 B. Żaden odczyt bieżący ani żadna prognoza dla przyjętego bloku nie przekroczyły limitu.
- W 300 sukcesach blok zmienił stan z MEM_RESERVE na MEM_COMMIT. W sześciu odmowach przed żądaniem pozostawało mniej niż 8 MiB do limitu. VirtualQuery potwierdziło zachowanie MEM_RESERVE na całym odrzuconym bloku, bez wzrostu przyznanych bajtów. W tych samych oknach po sygnale i przed końcem obserwacji odebrano po jednym komunikacie 10 z kluczem właściwej grupy i PID jej potomka, wszystkie na etapie response. Obie kontrole po 24 sukcesy bez komunikatu 10. Czas odbioru nie jest czasem wygenerowania zdarzenia.
- Po każdej odmowie surowy PeakJobMemoryUsed wzrósł dokładnie o 8 388 608 B i przekroczył limit. Zachowujemy wynik historyczny w 6/6 przypadkach. Pomiary na granicach operacji nie rozstrzygają, jak wyglądał stan w środku wywołania.
- W 8/8 sesji potwierdzono członkostwo przed wznowieniem, oba PID i czasy utworzenia, pakiety NEW_PROCESS, pełne MEM_FREE po zwolnieniu rezerwacji 416 MiB, nową odpowiedź na klawisz z, dwa kody wyjścia 79 i zero aktywnych po stop. Obszar rodzica pozostawał w jego procesie do zatrzymania grupy. Początkowo dostępne było co najmniej 110 916 972 544 B RAM. Kontrola zapasu przed żądaniami działała jako warunek dalszego wykonania, bez zapisu wartości liczbowych zapasu commit przy każdym kroku.

## Odtworzenie

[SHA-256 zebranych danych](data.sha256) obejmują 18 plików serii. Pierwszy test odtworzenia porównuje także te skróty.

Z katalogu repozytorium. Pierwsze dwa polecenia wyłącznie czytają dowody. Kolejne publikują do TEMP i uruchamiają nową serię na zgodnym, wolnym hoście. Katalog wyników musi być nowy.

```powershell
rtk proxy python -B spikes/AL.GroupCommitProbe/test_offline.py -v
rtk proxy python -B spikes/AL.GroupCommitProbe/verify.py docs/evidence/IT-0008C/group-commit/group-01
rtk proxy dotnet publish spikes/AL.GroupCommitProbe -c Release --no-self-contained --artifacts-path "$env:TEMP/AL-group-commit-01"
rtk proxy python -B spikes/AL.GroupCommitProbe/run.py "$env:TEMP/AL-group-commit-01/publish/AL.GroupCommitProbe/release_win-x64/AL.GroupCommitProbe.exe" docs/evidence/IT-0008C/group-commit/group-repeat
```

Po wykonaniu serii dodano tylko testy offline do projektu. Przeszło siedem testów obejmujących odtworzenie wyników, skróty wejść oraz celowe zmiany w kopiach w pamięci, m.in. nadwyżkę jednego bajtu, fałszywą prognozę, niepełną kalibrację, brak zdarzenia, zmianę klucza lub PID i niepewne sprzątanie.

Ograniczenia obejmują jeden host, zagnieżdżenie we wcześniejszym jobie (inheritedJob we wszystkich sesjach), dwa procesy, jedną wartość limitu oraz niepubliczną klasę informacji 28. U i P mogą pochodzić z tego samego księgowania systemowego. Niezależną obserwacją stanu stron jest VirtualQuery. Dalsza decyzja o warunku v2 wymaga recenzji i sprawdzenia przenośności odczytu U na innym obrazie Windows.
