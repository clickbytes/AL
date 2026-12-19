# IT-0008C · wynik łączny

**AL/R00 przyjęte w zakresie wykonalności na badanej konfiguracji Windows x64.** [Decyzja o 15:25 UTC](gate.md) poprzedza [statyczny host R01](../IT-0009/results.md). Zakończona później próba 30 minut dostarcza dodatkowego dowodu o sesji. [Plan](plan.md) i [chronologia](../IT-0008B/checkpoints.md).

| Dowód | Wynik i ograniczenie |
|---|---|
| [Zdarzenia Job Object](job-events/results.md) | 6/6 potwierdzeń przekroczenia właściwego limitu. Brak takich zdarzeń w obu kontrolach. Zmiana limitu o 64 MiB przesuwa odmowę o 8 bloków po 8 MiB. |
| [Wspólna pula](group-commit/results.md) | 32 MiB obciążenia rodzica zmniejszyły dostępną pulę dziecka o 32 MiB. [Niezależna kontrola](review/group.md) objęła 322 obserwacje. |
| [Ta sama sesja](combined/results.md) | CPU 4,510–4,633% dla limitu 5%, prawidłowe odmowy i powroty w 3/3 próbach. [Recenzja](review/combined-final.md) potwierdza wynik [GOV-03 v2](../../adr/GOV03.md). Pierwotna ocena szczytu FAIL w 3/3. Jedna z trzech zmian bieżącego odczytu o +16 KiB obala ścisłą prognozę zera. |
| [Transport](stream/results.md) | 24/24 przebiegi syntetyczne. Sprawdzono 18 720 MiB i 8640 zapytań. Dodatkowe 20 przebiegów wskazuje korzyść rozgrzewki tylko w wariancie lokalnym według zarejestrowanych progów. |
| [Ciągłość PTY](detach/results.md) | 31 wizyt przez 30 minut, 15 awarii klienta. Potwierdzone 62 migawki. 15 jawnych luk historii, ekran odzyskany przy żywym właścicielu. |
| [SoftwareGraph](handoff/results.md) | Świeży agent 8/8 w jednej próbie bez rozmowy. Zmiana wejść i podmiana kandydata wykryte. SG06 wciąż otwarte, [CodeGraph bez indeksu](../IT-0008B/cg/results.md). |

Zachować rozdzielenie stanu użytkownika, stanu procesu i historii terminala. Trwałe odtworzenie i przejęcie wejścia w GUI pozostają zadaniami kolejnych etapów. Skuteczność SoftwareGraph w innych projektach wymaga osobnego badania.
