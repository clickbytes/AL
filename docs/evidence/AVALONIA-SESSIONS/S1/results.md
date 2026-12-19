# G1 · izolacja zapisu pełnych sesji

Windows Native AOT · 19.12.2026 · [Przydziały i kryteria](../../../plans/AVALONIA-SESSIONS-S0-S4.md) · [Przegląd](checkpoints.md)

Paczka `8ee2bf0b03574d86b57e89abbe0acdcb` · [8/8](summary.json) · [WindowRecovery](WindowRecovery.txt) · [D1–D4, makieta i narzędzia](quick.txt) · [Próba P1/P2](snapshot.txt) · [Izolacja wejścia](workspace.txt)

Pierwszy przebieg ec3fc738 zaliczył R oraz WindowRecovery. Recenzja wykazała brak obsługi wielu okien w starszym dialogu. Po zmianie oba widoki otwierają układy przez WorkspaceRestoreCoordinator. Próba 6ae4fbc4 zatrzymała się na drugim otwarciu układu. Host wystawia 12 par kanałów, a siedem okien z osobnymi klientami paneli i katalogu przy zachowaniu klienta testowego potrzebuje 15. Rozdzielono próbę powtórzeń i próbę graniczną, a aplikacja raportuje odmowę połączenia i zwalnia okna niedokończonej operacji.

| Przypadek | Wynik |
|---|---|
| P1 | Zapis jednego okna z jedną kartą i jednym panelem zachował dokładnie jedno powiązanie z procesem hosta. Test używa przygotowanego procesu cmd. Automatyczny start domyślnej powłoki z interfejsu dotyczy S2. |
| P2 | A zawiera okno główne i okno paneli, B ma osobne okno główne. Równoległe zapisy trafiły do właściwych historii. Zapis z okna paneli zebrał oba okna A. Odczyt po obcym ID nie zwrócił danych. |
| Powtórzenie | Dwukrotne otwarcie całego zapisu od strony okna paneli zwiększyło liczbę okien A z 1 do 3, następnie 5 po zamknięciu dwóch wcześniejszych okien. Obie nowe wersje wczytano. Właściciel zachował prawa do trzech procesów testowych. |
| Zgodność | Testy odczytują oryginalny ładunek v1 i sprawdzają migrację SQLite, ponowny zapis v2 oraz wycofanie w razie awarii. Osobna próba kolejki wymusza opóźnienie i błąd pierwszego zapisu. |

Próby uruchomiono poleceniami D1–D4 i R z [procedury V7](../../../plans/AVALONIA-G2V-V4-V7.md), wave S1. Do odtworzenia użyć nowych katalogów wyników. Rejestry nie zawierają treści terminala.

[Próba przy limicie połączeń](pressure.txt) uruchamia snapshot-probe przy zmiennej środowiskowej AL_PROBE_CONNECTION_PRESSURE=1. Cztery okna i klient kontrolny wykorzystują 9 z 12 miejsc. Pierwsze otwierane okno uzyskuje dwa kolejne połączenia. Drugie otrzymuje ostatnie dla katalogu i nie może otworzyć panelu. Próba wymaga zachowania poprzednich okien i uprawnień, a następnie jednoczesnego otwarcia trzech nowych klientów. [Wynik wybranych powtórzeń](pressure.json).

**Granica odbioru** obejmuje model i izolację zapisu. Interfejs katalogu, dwupoziomowe renderowanie, wznowienie całości i fizyczne DPI mają odrębne bramki. Następny krok to S2.A, S2.L oraz S3.B.
