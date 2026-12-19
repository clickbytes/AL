# IPC + ConPTY — kontrola pod wstrzymanym odbiorem

14:16 UTC, 2026-12-18, przed implementacją. [IT-0006](../../IT-0006/al/results.md) mierzyło sterowanie na odtwarzanych bajtach. Hipoteza dotyczy odpowiedzi rzeczywistego procesu po zmianie szerokości, także przy zapełnieniu odbiornika danych.

- Osobny klient i właściciel w C# .NET 10 win-x64. Dwie losowo nazwane rury z CurrentUserOnly. Właściciel uruchamia wyłącznie kontrolowany proces TUI pod własnym Job Object przed wznowieniem. Limity czasu, job z kill-on-close, jawne potwierdzenie wyjścia.
- Warianty: normalny czytelnik, zatrzymany czytelnik i późniejsze odczytanie całości oraz stop przy wciąż zablokowanym strumieniu. Trzy powtórzenia każdego wariantu. Dla próby obciążenia użyć ograniczonego, powtarzalnego materiału syntetycznego. Oddzielnie zapisać rzeczywiste bajty PTY i ładunek testowy. Zablokowany producent nie może zająć całej pojemności ścieżki poleceń.
- Potwierdzić żądanie po odczytaniu szerokości i wysokości w potomku w ConPTY oraz wykazać zmianę wejścia po resize. Oczekujemy wszystkich potwierdzeń w ciągu 2 s na polecenie i zatrzymania drzewa do 5 s. Zmierzyć p50, p95, max, głębokość i liczbę odmów. Zmiana flagi w pamięci nie spełnia próby.
- Przy pełnym odczycie wymagać zgodności liczby, kolejności i skrótu danych. Przy stopie przed odbiorem oznaczyć przerwanie i policzyć przekazane lub oczekujące bajty bez twierdzenia, że klient je przetworzył. Zamknięcie obu stron i zero pozostawionych procesów obowiązują dla każdej próby. Bez testów na sesjach użytkownika.
- Wcześniejsze wyniki pozostają oddzielne. Ten test jednej sesji nie zamyka skalowania PERF-06. Przed serią ustalić szczegóły bodźca i zapisać hash programu.
