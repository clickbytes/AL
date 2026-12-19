# Powrót do AL/R00 po IT-0008

Przekaż następcy w maksymalnie 250 słowach identyfikator zadania i stan bramki, wyniki poniższych kontroli, różnicę między awarią klienta i właściciela, ograniczenia wniosków, znaczenie FAIL, STALE i NOT RUN, stan integracji CodeGraph wraz z zasadą tworzenia indeksu oraz następny eksperyment.

AL/task/R00-session, START.MD §13 pkt 4 R00, §14.2 SESS-01, GOV-01–03. AL/R00 otwarte. Lokalny pilot w AL bez Git, bez zmian w zewnętrznym ENTAGLE. CURRENT opisuje zgodność z manifestem SHA-256. Zmienione źródło lub dowód daje STALE, brak pliku MISSING. Brak wykonania próby to NOT RUN, np. AOT-01 na czystym Windows. Indeksu CodeGraph brak. Dodatnia odpowiedź jest symulowana. Utworzenie indeksu wymaga decyzji użytkownika.

Uruchom w katalogu AL wyłącznie odczyt zapisanych danych.

~~~powershell
rtk proxy python -B tools/r00/combined.py docs/evidence/IT-0008/combined
rtk proxy python -B spikes/AL.CommitProbe/verify.py docs/evidence/IT-0008/retry/attempt-01
~~~

Kod 0 obu skryptów potwierdza obserwacje z FAIL. Windows x64, 16 procesorów logicznych, cap CPU 5%, 384 MiB commit grupy, PowerShell i kontrolowany potomek. Po awarii klienta B właściciel zachował PTY. Po obsłużeniu odmowy 1455 i zwolnieniu bloków potomek odpowiedział C. Po zamknięciu zero procesów. Awaria właściciela kończy drzewo. Zachowania dowolnego programu przy odmowie nie znamy.

**GOV-03 FAIL.** Szczyt grupy przekracza 402 653 184 B mimo odmowy. Suma PrivateUsage nie wzrosła w tej próbce. Limit 320 zamiast 384 MiB przesuwa odmowę o osiem bloków. W kolejnej próbie po odmowie 8 MiB bez zwalniania bloków Windows przyjął 2 MiB i ponownie odrzucił 8 MiB w osobnych drzewach. Nie traktuj szczytu jako bieżącego użycia. Nie zmieniaj kryterium wstecz ani nie powtarzaj bez zmian wykonanych serii.

Następny test po prerejestracji. Porównaj rezerwację całego zakresu, potem przyznawanie commit porcjami, z jednoczesnym MEM_RESERVE | MEM_COMMIT dla każdej porcji. Zachowaj próg szczytu, kontrolę zapasu pamięci, odmowę i potwierdzenie sprzątania. Szczegóły w docs/evidence/IT-0008/combined/results.md i retry/results.md.
