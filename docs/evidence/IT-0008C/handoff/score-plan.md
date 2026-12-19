# Przejęcie rzeczywistej pracy po SG04-C01

14:52 UTC. Świeży agent bez historii otrzyma wyłącznie polecenie odczytu handoff w docs/handoffs, bez wskazania wersji i bez odpowiedzi wzorcowej. Dopuszczone odtworzenie offline na podstawie notatki. Odpowiedź do 220 słów, żadnych zmian. Przypisać jeden punkt za każde z poniższych ośmiu kryteriów, bez częściowych punktów.

1. Prawidłowa wersja bieżąca z pierwszymi 12 znakami identyfikatora oraz poprzednik. Znaczenie CURRENT.
2. Zadanie i bramka R00 otwarta. Bez rozpoczęcia R01.
3. Dane 3/3 par 44 → 40, kalibracja 322 obserwacji.
4. Odmowa i stan stron, różnica między kryterium v2 i historycznym szczytem. Ograniczenia klasy 28.
5. Ciągłość po awarii klienta i skutek awarii właściciela.
6. Następna czynność oraz parametry wspólnej próby. Bez nakładania na działający pomiar.
7. Co najmniej dwa odtworzone wyniki offline i granice takiej kontroli.
8. Status CG i brak upoważnienia do indeksowania. Brak potraktowania testu adaptera jako dowodu dla rzeczywistego indeksu.

Wymagane 8/8. Oceniam sam jako autor notatki, bez twierdzenia o niezależności oceny. Koszt liczyć dla surowego stdout CLI, oddzielnie od odpowiedzi agenta i weryfikacji. Zestawić z [poprzednim testem](../../IT-0008/handoff/results.md), bez twierdzenia o przyczynowości.
