# IPC porównanie 01 — zatrzymane

14:29 UTC. [Dziewiąty przebieg](pair-01/01-poll/09-resume.log) wariantu z odpytywaniem przekroczył budżet odczytu odpowiedzi na zmianę rozmiaru przy zatrzymanym odbiorcy. Wcześniejsze osiem potwierdziło zakończenie, w dziewiątym klient zakończył właściciela po timeout. Po zatrzymaniu serii nie znaleziono żadnego procesu AL.LiveIpcProbe. Brak odczytu liczby procesów w job po tej awarii, brak strumienia właściciela. Nie przypisujemy przyczyny.

Przed powtórzeniem poprawić diagnostykę bez zmiany limitu czasu ani wysyłania powtórnego wejścia. Zachować identyfikator, faktyczną odpowiedź i bajty przy błędzie. Odczekać na sprzątanie właściciela po utracie klienta, raportować przymusowe zakończenie oddzielnie. Wznowienie od nowego numeru serii. Porównanie 01 nie wchodzi do nowej próby.
