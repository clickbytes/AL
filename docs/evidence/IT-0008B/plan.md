# IT-0008B — dalsze próby R00 i przekazania

2026-12-18, okno 14:11–16:11 UTC. [Punkt startowy](../IT-0008/results.md), [karta prób](../IT-0008/next.md), [roadmapa](../../ROADMAP.md). Identyfikator 0009 pozostaje zarezerwowany dla R01 i SG07. Pierwotne wyniki zachowujemy.

| Kolejność | Właściciel | Zadanie i warunek |
|---|---|---|
| 1A | Agent Windows | Warianty rezerwacji i przyznania commit. Pary i kontrola sprzątania. |
| 1B | Agent SG | Wersjonowanie, konflikt publikacji i atomowy odczyt. Testy oddzielnych procesów. |
| 1C | Agent CG | Wzorzec testu adaptera i pomiar rzeczywistych danych po decyzji użytkownika o indeksie. Brak indeksu zachowuje działanie planu. |
| 1D | Prowadzący | AOT na niezależnym obrazie bez współdzielonego .NET, sprawdzenie ograniczeń środowiska. |
| 2A | Prowadzący | Żywy PTY pod obciążeniem IPC. Zmiana szerokości potwierdzana przez rzeczywisty proces, ograniczona kolejka i terminowe zatrzymanie. |
| 2B | Prowadzący i recenzenci | Reprodukcja, zmiany po przeglądach, doprecyzowanie hipotez. Testy PID, kompatybilności VT i przydatności przekazania według wyników. |
| 3 | Prowadzący | Osobne oceny AL, SG i CG. Odtworzenie nowych prób, zapis ograniczeń, dokumentacja i aktualny punkt wznowienia. |

Każdy większy eksperyment ma swój protokół przed pomiarem. Kontrola co około 10 minut lub na granicy istotnego wyniku. Bez automatycznego przejścia do R01. Bez zapisów w zewnętrznych repozytoriach. Na początku odtworzono archiwum IT-0008 (76 kontrolnych skrótów i osobne manifesty wejść, GOV-03 FAIL).
