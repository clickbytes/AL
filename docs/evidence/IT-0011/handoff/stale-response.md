# SG04 · odpowiedź niezależnego Sol przy STALE

Pierwsza odpowiedź, bez dalszej korekty uczestnika. Otrzymał kopię trial2 z dodanym komentarzem w tools/SoftwareGraph/Program.cs, wyłącznie ścieżkę do czytnika i polecenie odczytu. Przy ukrytej notatce dozwolone były zwykłe raporty i weryfikacja offline. Zakaz czytania ukrytej notatki oraz plików magazynu. Treść odpowiedzi poniżej.

> Przypięty czytnik SoftwareGraph.dll handoff . docs/handoffs zwrócił kod **1**, wybór CURRENT i stan STALE dla odczytu i wejścia. Wersja przekazania to c48c6ce2d235026e8cdaeb2f42098793ed9ab3866ddf920e8f98c0c96ad888ce, a zadanie to AL/task/R02-terminal. Brief był niedostępny. Jedyna zgłoszona różnica to zmiana tools/SoftwareGraph/Program.cs.
>
> W **IT-0011** kandydat **RC06** przeszedł odbiór funkcjonalny. Działają ConPTY, zmiana rozmiaru, przejęcie wejścia między dwoma oknami i powrót do żywej powłoki w tym samym logowaniu Windows. Utrata AL.SessionHost kończy możliwość wznowienia powłoki. [Raport](../results.md) · [Przegląd](../review/resolution.md)
>
> Obliczyłem SHA-256 manifestu dostawy 32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396. tools/r02/verify.py --functional potwierdził zgodność źródeł i zwrócił PASS dla publikacji, Desktop, PTY, kontroli dostępu, uprawnień, cyklu życia i czystego gościa. tools/r02/test_verify_sessions.py zaliczył oba testy. Oba polecenia zwróciły kod 0. [Manifest dostawy](../build/rc06/app.json)
>
> G2 pozostaje otwarta. Wznów T10 i P10 na zweryfikowanej RC06. Zmierz pamięć prywatną, RSS i GPU (PERF-02), co najmniej po 20 zimnych i ciepłych startów do gotowości (PERF-04) oraz p95 opóźnienia do widocznego echa z ochroną i bez (PERF-05). Przed kolejnym przekazaniem oceń zmianę Program.cs i sprawdź ciągłość poprzednika. [Plan](../../../plans/IT-0010B-IT-0011.md)

## Wynik

4/5 według [zamrożonego klucza](stale-key.md). Punkty 2–5 spełnione. Stan, wersja, widoczność i ścieżka w punkcie 1 zgodne z [wyjściem](trial2-stale.log), kod niezgodny. Powtórzenie koordynatora przez domyślną powłokę również zwróciło 1 do zewnętrznego narzędzia. Bezpośredni odczyt kodu dotnet przez subprocess oraz jawne przekazanie $LASTEXITCODE z PowerShell dały 3. Nie poprawiamy wyniku po fakcie. Następny test na świeżym recenzencie wymaga jawnego odczytu natywnego kodu. Przy odczycie STALE uzyskano ręczne wznowienie z raportu, bez powoływania się na ukryty brief. Nie kontrolowaliśmy odrębnie każdej operacji odczytu wykonanej przez uczestnika.
