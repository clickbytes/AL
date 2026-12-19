# IT-0008B · GOV-02 · historyczna tożsamość procesu

2026-12-18 · Przed próbą. Hipoteza: przy naturalnym ponownym użyciu PID uchwyt nowego procesu pozwala odrzucić starą parę PID + czas utworzenia i potwierdzić aktualną parę. Nie generować procesów w celu wymuszenia kolizji.

Zamrozić listę wcześniejszych własnych raportów z jawnym potwierdzeniem zakończenia. FILETIME zapisać jako dziesiętny string, bez konwersji przez liczby zmiennoprzecinkowe. Wybrać najnowszą ściśle wcześniejszą parę z takim samym PID. Sprawdzić ją i bieżącą parę przez ProcessLease.TryOperate na tym samym własnym uchwycie. Operacja może tylko odczytać tożsamość. Nie otwierać uchwytu po historycznym PID.

Wymagany wynik rzeczywisty to Reused, RejectedPrior i AcceptedCurrent jednocześnie prawdziwe. Przy braku wcześniejszej pary Reused i RejectedPrior mają być fałszywe, PriorCreated ma być null i próba recyklingu ma status NOT RUN. Przypadki syntetyczne oznaczać osobno. Nie zastępują naturalnego recyklingu.
