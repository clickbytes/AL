# IT-0004 — kontrolowany start drzewa procesów

2026-12-18 · Po zaliczeniu próby [PTY-01](../IT-0003/review-pty.json) · [Kryteria GOV-02](../../../START.MD#14-testy-pomiary-i-bramki-wydania)

**AL/01.** Rozszerzyć prototyp ConPTY o odrębną próbę chronionego uruchomienia. Utworzyć PowerShell w stanie zawieszonym. Przypisać go do własnego Job Object z kill-on-close i sprawdzić członkostwo przed wznowieniem. Oczekujemy, że zwykły potomek odziedziczy grupę. Utrzymać uchwyty tożsamości procesów do końca próby. Przerwać wyłącznie własne drzewo, potwierdzić wyjście rodzica i potomka oraz zerowy licznik aktywnych procesów.

**AL/02.** W próbie ujemnej wymusić odmowę systemu przy przypisaniu (np. uchwyt bez uprawnienia assign). Pierwsza instrukcja kontrolowanego skryptu tworzy znacznik w osobnym katalogu. Zaliczenie wymaga potwierdzonego błędu AssignProcessToJobObject, braku wznowienia i znacznika oraz zakończenia zawieszonego procesu. Ta sama komenda po poprawnym przydziale musi utworzyć znacznik. Powtórzyć test interakcji. Przy braku wiarygodnego wymuszenia ponownego użycia PID zarejestrować ograniczenie.

**SG/01.** Po sprawdzeniu zależności SG02 zarejestrować oba wyniki z wersją wejść i warunkiem oczekiwanym dla próby ujemnej. Sprawdzić trzy sytuacje: brak wyniku, poprawną odmowę i nieoczekiwany sukces przydziału. Tylko druga jest potwierdzeniem próby negatywnej.

**CG/01.** Na podstawie przypiętej paczki porównać CLI JSON, MCP i moduł SDK. Ustalić obsługę błędu inicjalizacji, limitów i sygnalizacji niepełnego wyniku. Nie zakładać indeksu AL. Sprawdzić ścieżki bez indeksu na syntetycznym wejściu. Odróżnić obserwację od odczytu kodu.

**Odbiór.** Sprawdzić własność uchwytów i cleanup na ścieżkach błędu, ponowić próbę dodatnią i ujemną, zapisać osobne kody i czasy. Umieścić wyniki pod al/, sg/ i cg/. Przed IT-0005 ustalić okna, tolerancje i maksymalną wielkość obciążenia.
