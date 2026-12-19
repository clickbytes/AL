# IT-0010B · założenia przed integracją

Początek 16:41:08 UTC, G1 o 18:41:08, koniec o 21:41:08. [Plan](../../plans/IT-0010B-IT-0011.md), [wynik b4](../IT-0010/results.md), [baza](baseline.json). Archiwum skopiowane przed zmianami. K prowadzi integrację, T sprawdza kolejkę, P politykę, S zakres SG. Maksymalnie czterech uczestników. NO_INDEX.

Automatyczna kontrola przerwała zlecenie powtarzania fal niedokończonych wiadomości na żywym transporcie. Zachowujemy [historyczną bazę](../IT-0010/pressure/recovery.md). Rozdzielamy model terminów w pamięci, regresję i pracę poprawnych klientów. Model nie jest pomiarem systemowym. Przy istotnej niewiadomej dla IPC-01 lub IPC-02 pozostawić OPEN.

## Poprawni klienci · porównanie A/B

Każdy wariant managed i Native AOT ma trzy procesy właściciela kolejno. W każdym pięć dziesięciosekundowych okien, w każdym pięć par pomiar i status uruchomionych z dwóch wątków w odstępie dwóch sekund między parami. Potem prawidłowy pomiar kontrolny. Osobny GUID, rzeczywiste procesy, wejścia syntetyczne. Sprawdzić ciągłość PID, czasu startu, generacji, rozdzielność identyfikatorów, dokładne wyniki, brak odmów, poprawne wyjścia i samoczynne zakończenie właściciela. Oczekujemy 165 prawidłowych odpowiedzi roboczych na publikację plus trzy pierwsze statusy. Rejestrować uchwyty i private commit po każdym oknie, medianę, p95 i maksimum czasu odpowiedzi z narzutem CLI. Wartości informacyjne. Współbieżne kompilacje oznaczyć w raporcie. Przerwać przy pierwszej niespójności. Dane A i B oceniać tą samą metodą.

## Kontrakt

- Rozróżnić zajęcie lub niepewność od braku słuchacza, bez automatycznego powtórzenia wysłanej operacji. Po odłączeniu nie wolno zwolnić aktywnej pracy przed zakończeniem handlera.
- Tożsamość wystawia host po sprawdzeniu użytkownika, sesji i obrazu. Klucz co najmniej PID i czas utworzenia. Dostępy status i measure niezależne. Pierwsze nadanie tylko dla uprawnionego procesu. Cofnięcie zapisu w kolejce skutkuje access_denied przed efektem. Zmiana wersji i ponowne połączenie nie przywracają starego nadania. Jawne ponowne nadanie przywraca wyłącznie określone uprawnienie. Start operacji pod kontrolą wersji to granica decyzji. Nie deklarujemy wycofania już wykonanej zmiany. Testować również wygasłe generacje. Nie poszerzać zaufania o obcy obraz.
- SG niezależnie. Nowe źródła w nowym katalogu muszą zmieniać status. Bin i obj wyłączone. Dawne manifesty nadal czytelne. Dwie aktywne rezerwacje różnych zadań z tym samym plikiem muszą się wykluczać. Rozłączne mogą działać równolegle. Zmiany tylko w AL.
