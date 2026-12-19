# SG04 · powtórzenie przy nieaktualnych wejściach

Drugi niezależny recenzent bez historii otrzymał to samo zadanie, [niezmienioną kopię](trial2-stale.log), polecenie z jawnym przekazaniem natywnego kodu do narzędzia zewnętrznego oraz polecenie zwrócenia kodu czytnika. Nie znał [klucza](stale-key.md) ani odpowiedzi poprzednika. Poniżej odpowiedź z odnośnikami dostosowanymi do położenia tego raportu.

> Przypięty czytnik handoff dla IT-0011 / R02-terminal zwrócił STALE (CURRENT, wejście STALE) z natywnym kodem 3. Wersja c48c6ce2d235026e8cdaeb2f42098793ed9ab3866ddf920e8f98c0c96ad888ce, poprzednik fe911d99a843c9f3585ef6ad9f1898999f6023d52a56f78137bd0d17d79ca171. Brief jest niedostępny w odczycie. Jedyna zgłoszona różnica to zmiana tools/SoftwareGraph/Program.cs. Przed kolejnym przekazaniem należy ocenić tę różnicę i ciągłość poprzednika.
>
> RC06 przeszedł odbiór funkcjonalny. tools/r02/verify.py --functional zwrócił PASS dla publikacji, Desktop, PTY, dopuszczania klientów, uprawnień, cyklu życia i czystego gościa. Potwierdził też zgodność źródeł. Niezależnie obliczyłem SHA-256 [manifestu dostawy](../build/rc06/app.json) 32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396. Pole manifestSha256 odczytu przekazania ma wartość dbd9e382f824f76981a14d8a8057c164452c72354d27c5011d7bc06fbc236213.
>
> AL.SessionHost utrzymuje powłokę po zamknięciu GUI i pozwala dołączyć ponownie w tym samym logowaniu Windows. Utrata hosta uniemożliwia wznowienie tej powłoki. [Raport](../results.md)
>
> Bramka G2 pozostaje otwarta. Wznów T10 od pomiaru pamięci prywatnej, RSS i GPU oraz co najmniej 20 zimnych i 20 ciepłych startów do gotowości wejścia. W P10 porównaj p95 opóźnienia do widocznego echa z ochroną i bez niej przy tym samym obciążeniu. Następnie przeprowadź końcowy przegląd G2. [Plan](../../../plans/IT-0010B-IT-0011.md)

5/5 według tego samego klucza. Zachowano [pierwszą ocenę 4/5](stale-response.md). Zmiana polecenia i zmiana recenzenta wystąpiły razem. To powtórzenie zadania po poprawce instrukcji, bez wnioskowania o wielkości efektu tej poprawki.
