# IT-0005 — ciągłość sesji i limity drzewa

Prerejestracja 2026-12-18 przed pomiarem. Warunek startu części zasobowej to dodatnia i ujemna próba [IT-0004](../IT-0004/plan.md). Dla kontekstu SG wymagane weryfikowane źródła i graf zależności.

## AL — metodyka GOV-01, GOV-03 i SESS-01

Celem jest pomiar wspólnego Job Object, w którym PowerShell uruchomiony przez ConPTY oraz jego potomek pozostają pod kontrolą właściciela po odłączeniu i utracie procesu klienta. Pomiary wyłącznie na syntetycznej pracy. Nadzorca zachowuje uchwyt job z kill-on-close, czyta PTY i ma zegar bezpieczeństwa. Zamknięcie dotyczy tylko uruchomionego przez próbę drzewa.

1. Przed wznowieniem ustawić i odczytać z OS parametry job oraz członkostwo. Odnotować liczbę procesorów logicznych i ewentualny nadrzędny job. Dla CPU użyć 5% (CpuRate=500). Na tym hoście z 16 procesorami logicznymi odpowiada to średnio 0,8 procesora. Do porównania zastosować 15% (1500) przy identycznym obciążeniu. Ograniczyć obciążenie do maksymalnie czterech wątków obliczeniowych w potomku.
2. Hipoteza: po rozgrzaniu limit 5% obniża wykorzystanie całego drzewa w porównaniu z 15%. Mierzyć przyrost TotalUserTime + TotalKernelTime job podzielony przez czas monotoniczny i liczbę procesorów logicznych. Zbierać próbki co ok. 1 s po co najmniej 2 s rozgrzewki. Minimum 10 s pomiaru na przebieg, 3 powtórzenia obu wariantów, zmieniać kolejność, wykonywać sekwencyjnie. Zaliczenie wymaga postępu, średniej każdego przebiegu nie większej niż limit + 2 punkty procentowe oraz mediany kontroli wyższej od mediany dla 5% o co najmniej 3 pp. Osobno raportować odchylenia krótkich próbek. Miara czasu CPU jest przybliżeniem kwoty cykli. Przy ciaśniejszym limicie hosta wynik porównawczy jest nierozstrzygnięty.
3. Dla pamięci ustawić limit commit 384 MiB całego drzewa. W oddzielnej sesji z potomkiem alokować i dotykać porcje po 8 MiB do kontrolowanej odmowy. Górna granica żądanych alokacji potomka 416 MiB. Zmierzyć JobMemoryLimit i PeakJobMemoryUsed, liczbę udanych porcji i kod pierwszej odmowy. Zaliczenie wymaga co najmniej jednej udanej porcji, odmowy przy próbie przekroczenia limitu, braku przekroczenia limitu przez szczyt job oraz sprzątnięcia drzewa. Nie obciążać systemu przy presji pamięci.
4. Przynajmniej w jednej próbie CPU przeprowadzić odłączenie i wymuszone zakończenie własnego procesu klienta. Właściciel i PTY pozostają żywe. Porównać ID sesji, generację, proces PowerShell i potomka, postęp licznika w trakcie nieobecności oraz nowy dowód wejścia po ponownym podłączeniu. Zamknąć sesję i odczytać zero aktywnych procesów.
5. Oddzielić test grupy zasobów od testu transportu i życia klienta. Zachować ścieżkę regresji dla PTY-01 i GOV-02. Powtórzyć krytyczny przebieg po zmianach w uruchamianiu procesu. Przed dostosowaniem metody zachować pierwotne wyniki.

Źródła definicji Windows: [kontrola CPU](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information), [limity pamięci](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information), [rozliczanie czasu job](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_accounting_information).

## SG i CG

- SG04. Przekazać wycinek grafu R00 do nowej sesji. Pytanie oraz klucz z IT-0001 zachować bez zmian. Najpierw porównać sam dokument z pakietem ograniczonym do 6000 tokenów (jawnie określić sposób pomiaru). Pakiet musi zachować krytyczne ograniczenia, źródła i wykaz braków. Sprawdzić budżet zbyt mały na pełne dane. Odróżnić ocenę treści od rzeczywistego wznowienia pracy z raportu.
- CG04. Ustalić, czy CLI lub SDK zapewnia pełny i przyrostowy eksport, w tym usunięcia. Porównać możliwość odtworzenia stanu po przerwaniu na syntetycznym wejściu. Przy braku indeksu podać ograniczenie pomiarów.
- EVAL. Prowadzący przelicza wyniki z próbek, sprawdza zamknięcie drzewa i niezależnie odtwarza krytyczne przypadki. Wyniki zapisać osobno według [roadmapy](../../ROADMAP.md).
