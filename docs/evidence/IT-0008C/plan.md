# IT-0008C · dowód dla grupy procesów i koszt pracy pod obciążeniem

Ciąg dalszy [IT-0008B](../IT-0008B/plan.md). Przeglądy obu torów mają [wspólny dziennik](../IT-0008B/checkpoints.md). Część dotycząca portu ma własny [wcześniejszy plan](job-events/plan.md). Poniższe decyzje po wynikach portu pochodzą z 14:33 UTC.

1. Przy stałym JobMemoryLimit sprawdzić, czy dodatkowy commit rodzica zmniejsza dostępną pulę dziecka. Przewidywanie dla +32 MiB to cztery bloki mniej po 8 MiB. Recenzja przed pomiarem. Odróżnić odmowę, przyjęte strony i maksimum. Pierwotne kryterium szczytu pozostaje bez zmian.
2. Jeśli ta zależność wystąpi, połączyć test z wymuszoną utratą klienta, sprawdzeniem postępu i CPU w tej samej sesji. Niezależnie uzupełnić rozpoznawanie starego właściciela PID na żywym procesie.
3. Po sprawdzeniu pojedynczej sesji IPC przejść do osobnego testu PERF-06 i PERF-07 na wielu połączeniach. Za każdym razem rejestrować kierunek, czas, definicję tempa, poprawność danych, maksymalny bufor i koszt sterowania. Zachować rozróżnienie strumieni syntetycznych i rzeczywistej interakcji ConPTY.
4. SoftwareGraph przechowuje już pierwszą wersję IT-0008 pod skrótem `b7eddee16ba716c6744a7e92dd876ae3902f3ce69a45729fc30960f87b42d4a0`. Sprawdzić przekazanie nowszego obrazu pracy, odczyt obu wersji i reakcję na spóźnionego autora. Przy braku indeksu CodeGraph raportować NO_INDEX oddzielnie od testów adaptera.

Kryterium przejścia AL pozostaje w [§13](../../../START.MD). Dowody cząstkowe podlegają ponownej ocenie przy zmianie warunków. Nie uruchamiać R01 na podstawie pojedynczej próby.
