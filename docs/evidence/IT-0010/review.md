# IT-0010 · niezależna kontrola brokera

Próba 2026-12-18, managed dev11 na Windows, przed dodaniem opcji czasu bezczynności. Powtórzenie przez `rtk proxy python -B docs/evidence/IT-0010/review/smoke.py PATH_TO_EXE`. SHA-256 AL.Runtime.dll wynosi `8291160dea86f0e1d10287e34c3ede4675586484e2c3ba4363107ca47cdf7f2b`.

Instancja `82a0ff4b-b85f-40a5-89fe-1c5556265073`. Bez właściciela wskazana generacja dała owner_unavailable. Osiem klientów zwróciło osiem różnych requestId, oczekiwane komórki i zgodne wyświetlenia. Wspólny PID 23100, generacja `b723ec5b-78c4-45df-ba35-04a70e3b9620`. Błędna wersja dała protocol_mismatch, obca generacja stale_generation. Właściwa referencja nadal działała. Po 4 s zwróciła owner_unavailable. Jawne wywołanie bez generacji dało PID 26576 i generację `0bae6bc1-c99b-4f4f-8a04-12ccfce0c7f0`. Próba nie mierzy nakładania procesów ani kodu zakończenia właściciela.

## Ryzyka z przeglądu źródeł

- **IPC-02.** BrokerClient.Validate sprawdza korelację i rodzaj JSON. Pusty obiekt jako wynik measure przeszedłby przy poprawnej kopercie. Tak samo wynik status podstawiony za pomiar. Dodać sprawdzanie odpowiedzi według operacji przez typowane konteksty JSON z wymaganymi polami, odrzucaniem nadmiarowych pól i testami obu przypadków. To wniosek z kodu, bez symulowania obcego procesu.
- **IPC-01.** Po timeout w BrokerSession zakończone połączenia mogą ukrywać nadal zajęty dispatcher. BrokerServer po bezczynności przestanie wtedy nasłuchiwać, a DisposeAsync będzie czekać na handler, zachowując mutex. Obecny licznik nie blokuje się w ten sposób. Przed wprowadzeniem długich operacji uzależnić bezczynność także od pracy dispatchera. W teście z blokadą dłuższą od obu terminów sprawdzić dostępność status, utrzymanie właściciela i wyjście po zwolnieniu pracy.

Rozdzielenie wyboru właściciela, protokołu, walidacji procesu i kolejki pozwala testować te przypadki oddzielnie. Brak automatycznej ponownej wysyłki po nawiązaniu połączenia. Wynik jednej próby managed nie rozstrzyga pełnych bramek IPC ani AOT.
