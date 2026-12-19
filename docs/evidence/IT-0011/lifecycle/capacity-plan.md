# P9 · ponowne użycie miejsc po wyjściu rzeczywistych powłok

Dodatkowa próba po ustaleniu kosztu przeglądu sesji. Zamiast adaptera pamięciowego z testu jednostkowego używamy osobnych procesów CMD. Plan przed wykonaniem, 18 grudnia UTC. Porównanie zwykłego RC06 i tej samej wersji B z wstępnym przeglądem, bez wewnętrznych liczników. Nowa sonda wyłącznie w kopiach laboratoryjnych.

1. Jeden klient tworzy cztery sesje, drugi cztery kolejne. Każda powłoka zwraca własny znacznik. Oczekujemy ośmiu odrębnych sesji i zgodnego spisu. Kolejne polecenie utworzenia zwraca session_limit. Istniejące sesje zachowują prawa i tożsamość.
2. Pierwszy klient wysyła exit w swoich czterech powłokach. Drugi jednocześnie wymaga nowych odpowiedzi w swoich czterech. Na podstawie uchwytów sprawdzamy zakończenie pierwszych procesów. Oczekujemy możliwości utworzenia czterech kolejnych sesji w ciągu 5 s od wyjścia poprzednich. Czas ten jest progiem diagnostycznym. Dopuszczamy jawną odmowę do czasu zwolnienia miejsca.
3. Wszystkie osiem sesji ponownie odpowiada, pełny spis zgadza się po obu stronach. Każdy klient kończy swoje sesje. Oczekujemy wyjścia procesów, pustego spisu i samodzielnego wygaśnięcia właściciela. Wykonać serię ABBA. Nie zmieniamy konfiguracji, limitów ani wyboru publikacji. Porażkę zachować i wyjaśnić.
