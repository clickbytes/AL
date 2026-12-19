# T5 · rzeczywista kolejka, prawidłowe wywołania w procesie

Uzupełnienie modelu limitów. Ten test uruchamia pełny BrokerSession, autoryzację, dyspozytor, kolejkę i kontrolowany handler na wejściu do rzeczywistego modułu. Bez transportu i bez uruchamiania zewnętrznych klientów. Wcześniejszy test BrokerPressure odpowiada za pojedynczą regresję transportu na Windows. Tego scenariusza nie wliczamy do liczby fal niepełnych ramek.

Przed uruchomieniem. Managed i Native AOT, każdy 3 sesje po 5 fal. W każdej fali 16 poprawnych poleceń, pierwsze wstrzymane na barierze, 8 łącznie dopuszczonych i 8 jawnych odmów. Podczas pracy kontrola co 250 ms cztery razy. Po zwolnieniu bariery przechodzi 8 przyjętych operacji, potem świeży pomiar i status. Sprawdzić generację i ID odpowiedzi, dokładny zbiór efektów bez powtórzeń, poprawność wyświetlonej wartości, opróżnienie i kontrole, liczbę uchwytów i pamięć prywatną. Przerwa do kolejnej fali 250 ms. Czas opróżnienia do 6 s, budżet właściwego żądania 2000 ms. Zatrzymać na pierwszej niezgodności.

Wynik oczekiwany na publikację testową to 330 odpowiedzi, w tym 135 pomiarów, 120 odmów i 75 statusów. Czasy odpowiedzi wewnętrznych nie są porównywalne z narzutem CLI. Pamięć dotyczy całego procesu testowego z obserwatorem.
