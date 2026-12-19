# Korekta walidacji przed pomiarem

18 grudnia 2026, 14:59 UTC. Pierwsze przekazanie [inputs.sha256](inputs.sha256) ma status **STALE** po [recenzji](../review/combined-plan.md). Zachowano pierwotny plan, kod C# i progi. Nowy zestaw wejść obejmuje również tę notatkę i odrębny moduł walidacji księgowania.

1. Po zatwierdzeniu zakresu U, P oraz PrivateUsage potomka muszą obejmować co najmniej przyznane bajty. Odczyty PrivateUsage rodzica i potomka oraz JobMemory następują kolejno. W tym czasie wątki i runtime nadal mogą zmienić commit. Nie ma gwarancji atomowego obrazu. Zapisujemy różnicę U−P w bajtach przy każdej wspólnej obserwacji, także przy znacznikach rodzica i klientach. Nawet przy małej niezerowej różnicy blokujemy PASS jako nierozstrzygnięty bez przypisywania przyczyny. Nie dopasowujemy odczytów, nie ponawiamy pomiaru dla uzyskania zgodności i nie zwiększamy limitu 402 653 184 B. Zaobserwowana nadwyżka U lub P nadal oznacza FAIL, także przy różnicy między nimi.
2. Szczyty z obu klas informacji są odczytywane kolejno. Dopuszczamy wzrost w porządku odczytów. Wymagamy niemalejącego ciągu obejmującego oba źródła, oba znaczniki rodzica, punkty sesji i przydziały oraz identycznego końcowego maksimum. Sprzeczność blokuje akceptację i wymaga diagnozy. Historyczne przekroczenie szczytu raportujemy osobno.
3. Przedział start–measured w mikrosekundach pomnożony przez 10 musi pomieścić czas ostatniej próbki w jednostkach 100 ns.
4. Pakiet 10 odebrany w response lub grace ma czas odbioru od responseUs do endUs włącznie. Nadal wymagamy właściwej sekwencji, klucza i PID.
5. Próba startup-stop ma pozostawić puste wszystkie pola pracy po wznowieniu i recovered=false. Sprawdzamy także brak znaczników w ConPTY i brak zgłoszenia pojawienia się innego procesu.

Sprzeczny zapis przerywa automatyczny audyt. Zachować surowe dane do wyjaśnienia. Powodzenie techniczne odtworzenia może współistnieć z FAIL lub INCONCLUSIVE. Osobno sprawdzić wynik kontroli, trzech sesji i niezależnej recenzji.
