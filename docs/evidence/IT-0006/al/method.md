# IT-0006 · AL/01 · metoda przed pomiarem

2026-12-18 · .NET 10 win-x64 Release. Jedna syntetyczna sesja. Naprzemienne pary lokalnie/IPC, IPC/lokalnie, lokalnie/IPC. Osobny proces uruchamiający każdą próbę. W IPC drugi proces obsługuje ruch. Kontrola przez JSON z jednym oczekującym żądaniem i potwierdzeniem. Dane z [TUI](../../IT-0003/al/pty-01.json) powtarzane cyklicznie do 32 MiB w ramkach 16 KiB.

1. Oddzielić zestawienie połączenia, rozgrzać 30 wywołań. Zmierzyć 120 rund resize w spoczynku.
2. Uruchomić dane, bez odczytu sprawdzić pełną kolejkę (4 ramki) i brak postępu przez co najmniej 50 ms. Sprawdzić 120 potwierdzeń przy zatrzymanym odbiorcy. Wznowić odczyt i zebrać 120 rund podczas przesyłania. Jeśli dane skończą się wcześniej, odnotować to ograniczenie.
3. Porównać bajty, kolejność i odnotować skrót. Zmierzyć czas od wznowienia do odbioru ostatniej ramki, bez pauzy początkowej. Wymusić odmowę dodatkowej ramki i anulowanie oczekującego zapisu w pełnej kolejce. Zakończyć obie strony i sprawdzić kod procesu.
4. Zapisać czasy wszystkich rund w mikrosekundach. p50 i p95 liczyć metodą najbliższej rangi w każdej próbie. Limit 2 s odnosi się do wykrycia blokady, nie do jakości użytkowej. Nie uruchamiać razem z próbami obciążeniowymi governora.
