# Diagnostyka po pierwszym pomiarze

2026-12-18 · Przed poniższymi próbami znane były różnice z planu. Wynik punktowy pozostaje zamrożony. Dodatkowe próby mają wyłącznie zawęzić przyczynę. Ten sam ekran 12×5 i resize do 6, potem do 12 kolumn. Dane w jednej porcji UTF-8. Oba silniki managed.

1. Dla abcdefghi i abcde界fg sprawdzić wiersz z kursorem, ten sam po CR oraz po CR LF. Jeśli decyduje obecność kursora w wierszu, CR LF powinno zmienić wynik, a samo CR nie.
2. Przesunąć 界 przez granicę zawijania, stosując prefiksy abcd, abcde, abcdef, zawsze z końcówką fg. Dla Devolutions podejrzewamy zachowanie pustej kolumny wyłącznie gdy pozostaje jedno wolne miejsce przed szerokim znakiem.

Nie zmieniać ustawień silników ani modyfikować wyników pierwszej próby.
