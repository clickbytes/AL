# AL/R00 — przekazanie po IT-0008

Zadanie AL/task/R00-session, §13 R00 pkt 4 i §14.2 SESS-01, GOV-01–03 w START.MD. R00 otwarte. Lokalny pilot AL, bez Git i bez zapisów w ENTAGLE. Manifest przypina bajty źródeł i raportów. CURRENT potwierdza ich zgodność, nie oznacza zaliczenia.

Zweryfikuj istniejące trzy pomiary z katalogu AL bez uruchamiania obciążenia.

~~~powershell
rtk proxy python -B tools/r00/combined.py docs/evidence/IT-0008/combined
~~~

Kod 0 oznacza poprawne odtworzenie obserwacji, w tym FAIL. Warunki Windows x64, 16 procesorów logicznych, cap CPU 5%, 384 MiB commit grupy, PowerShell i kontrolowany potomek. Po awarii klienta B właściciel zachował PTY. Po obsłużeniu odmowy 1455 i zwolnieniu bloków potomek odpowiedział C. Po zamknięciu zero procesów. Awaria właściciela kończy drzewo. Zachowania dowolnego programu przy odmowie nie znamy.

**Blokada GOV-03.** Przy ostatniej próbie alokacji po 8 MiB szczyt grupy przekracza 402 653 184 B mimo odmowy. Suma PrivateUsage nie wzrosła w tej próbce. IT-0008/memory potwierdza przesunięcie odmowy o osiem bloków przy zmianie limitu o 64 MiB. Szczyt i sumy procesów mierzą różne rzeczy. Nie zmieniaj kryterium wstecz. Kolejny test powinien rozdzielić zapis szczytowy i faktycznie dostępny commit. Porównaj identyczny stan po odmowie z próbą mniejszego żądania bez uprzedniego zwolnienia bloków. Najpierw zapisz hipotezę, granice i sprzątanie. Nie powtarzaj bez zmian serii 320/384.

AOT-01 na czystym Windows bez .NET i dodatni odczyt indeksu CodeGraph to NOT RUN. Tworzenie indeksu wymaga decyzji użytkownika. SG06 ma symulację i działający brak indeksu. STALE oznacza niezgodność bieżących wejść z dowodem historycznym. Szczegóły w docs/evidence/IT-0008/combined/results.md, memory/results.md i ../IT-0007/sg/results.md. Po zmianie kodu ponów testy przed aktualizacją przekazania.
