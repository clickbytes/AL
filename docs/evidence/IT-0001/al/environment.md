# IT-0001 · AL/01 i AL/02 · 2026-12-18

## AL/01 — PASS

Pobrano [ModuleApps 0.3.0](https://github.com/ppotepa/ModuleApps/tree/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e) do osobnego katalogu `%TEMP%\AL-IT0001`. [HEAD](attempt-01/02-head.log) wskazał `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`, a [kontrola przed kompilacją](attempt-01/03-status.log) nie wykazała zmian.

| Obszar | Stan przed próbą |
|---|---|
| [Windows i zasoby](attempt-01/09-hardware.log) | Windows 10 IoT Enterprise LTSC 10.0.19044 x64, Core i5-12600K, 16 procesorów logicznych, obciążenie CPU 10%. System widział 127,8 GiB RAM, wolne 115,0 GiB. Wolne miejsce na C 154,5 GiB, na E 259,4 GiB. Plan Revision - Ultra Performance. |
| Narzędzia | [PowerShell 7.6.6](attempt-01/05-pwsh.log), [.NET SDK 10.0.403 i runtime 10.0.14 win-x64](attempt-01/04-dotnet.log), [Python 3.14.7](attempt-01/06-python.log), [Node.js 24.19.0](attempt-01/07-node.log), [npm 11.17.0](attempt-01/08-npm.log). |
| [Narzędzia natywne](attempt-01/10-native.log) | Znaleziono MSVC 14.51.36231 dla x64 (cl i link) oraz Windows SDK 10.0.26100.0 (Windows.h i kernel32.lib x64). Publikację Native AOT sprawdzi IT-0002. |

## AL/02 — PASS w próbie 01

[Logi](attempt-01/) zawierają czas UTC, katalog, polecenie, połączone wyjście standardowe i diagnostyczne, kod wyjścia i czas ścienny w sekundach. Zastąpiono lokalną ścieżkę profilu przez `<PROFILE>`. Nie mierzono kosztu pieniężnego ani zużycia tokenów. Stan lokalnych pamięci podręcznych nie był kontrolowany.

| Etap | Czas | Wynik |
|---|---:|---|
| [Build Release](attempt-01/11-build.log) | 8,55 s | 0 ostrzeżeń i 0 błędów |
| [Runtime Release](attempt-01/12-runtime.log) | 2,47 s | 6 PASS |
| [Pełny Verify.ps1](attempt-01/14-verify.log) | 172,98 s | Kod 0, 131 komunikatów PASS oraz 9 testów CLI OK |

[Tuż przed pełną próbą](attempt-01/13-resources.log) odczytano obciążenie CPU 11%, wolne 113,4 GiB RAM i 154,3 GiB na C. Wybrano ustawienia domyślne [Verify.ps1](https://github.com/ppotepa/ModuleApps/blob/287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e/tests/Verify.ps1), czyli 64 klientów w Stockroom i katalog bazowy `.test-release`. Osobny test Soak ma własne parametry domyślne (8 klientów, 2 repliki, 10 s). Opcjonalne zapytania do NASA i JPL wymagają `-Live` i pozostają poza zakresem.

### Zakres pełnej próby

Liczby w tabeli oznaczają wiersze zaczynające się od `PASS ` w [logu](attempt-01/14-verify.log). Niektóre scenariusze powtarzają się w różnych konfiguracjach. Szybki test z osobnego uruchomienia nie wchodzi do sumy.

| Grupa | PASS | Dodatkowe wyniki |
|---|---:|---|
| Platforma, runtime, pakiety | 9 | Ponownie 6 kontroli runtime, 3 kontrole z użyciem lokalnych pakietów |
| Repliki, aktualizacja, przywracanie i Soak | 4 | Soak osobno wykonał 40 197 żądań w 10,10 s bez błędów |
| ReplicaLab | 6 | Przełączanie, wygaszanie ruchu, zabezpieczenia przeciążeniowe, restart i OTLP |
| Stockroom i Warehouse | 5 | 3 tryby po 1280 żądań przy 64 klientach, walidacja 2 modułów i 1 operacji |
| NeoWatch, testy modułów i granic zależności | 27 | 24 kontrole modułów i 3 granic |
| NeoWatch, regresja i dostarczanie zdarzeń | 9 | Migracje, odzyskiwanie i zagnieżdżone IPC |
| NeoWatch, testy Smoke | 71 | 16 w trybie domyślnym, 18 w IPC, 37 w Direct |

Na końcu CLI zgłosił osobno 9 testów OK i poprawną walidację 5 modułów z 9 udostępnianymi operacjami. Nie wykryto błędów ani pominiętych testów w zakresie domyślnym. npm ostrzegł o braku wpisu `allowScripts` dla `esbuild@0.28.2`. Panel zbudował się bez zmiany uprawnień.

Po eksporcie oraz kompilacji panelu [status](attempt-01/15-status.log) zgłaszał 44 pliki w kopii tymczasowej. [Git ostrzegł o konwersji LF na CRLF](attempt-01/16-diff.log). [Porównanie z HEAD](attempt-01/17-content.log) po normalizacji Git zwróciło 0 bez różnic. [Status](attempt-01/18-status.log) nadal wskazywał te pliki. Do niezależnej próby zaleca się świeży checkout.

Wynik potwierdza gotowość frameworka do prób IT-0002 i IT-0003. Nie sprawdzano jeszcze publikacji AOT, obsługi ConPTY ani ciągłości procesu terminala.
