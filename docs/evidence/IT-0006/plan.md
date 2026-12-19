# IT-0006 — koszt IPC i niezależność sterowania

2026-12-18 · AL po AOT i PTY-01. CG05 po CG03–04.

Porównać przekazanie lokalne i dwa oddzielne named pipes między procesami na bieżącym koncie. Hipoteza: zatrzymanie odbiorcy danych nie zablokuje sterowania. JSON i binarny strumień dla jednej sesji, .NET 10 win-x64 w spikes/AL.IpcProbe.

- Trzy przebiegi obu wariantów. Min. 100 małych żądań w spoczynku i podczas obciążenia po rozgrzewce. p50 i p95, błędy, bajty, czas i limit pamięci własnych buforów. Oddzielić start procesu.
- Przesłać min. 20 MiB/próbę. Testować fragmentację i kontrolowane zatrzymanie odbiorcy. Wymagać identycznych bajtów, odrzucenia nadmiarowej pracy, ograniczonego buforowania i potwierdzenia poleceń przy zatrzymanym strumieniu w ciągu 2 s. Ten próg służy wykryciu blokady.
- Wymusić anulowanie zapełnionego kanału, zamknięcie obu stron i wyjście procesu bez osierocenia. Sprawdzić zbyt dużą ramkę i niedokończony odczyt. Własne procesy z twardym czasem zakończenia. Podać luki względem IPC-01, PTY-02, PERF-06 i PERF-07. Bez jednoczesnego testu CPU/RAM.
- SG06 i CG05. Porównać brak indeksu i kontrolowane scenariusze (pusta odpowiedź, dopasowanie, limit, błędna rewizja, wadliwy JSON, timeout). Oddzielić stderr. Zachować odczyt zadania przy braku indeksu. Zaznaczyć, które wyniki pochodzą z symulacji.
