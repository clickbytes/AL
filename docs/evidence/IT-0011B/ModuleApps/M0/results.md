# M0 · zgodność i baza pomiaru

[Metoda i hipotezy](method.md) · [Plan](../../../../plans/MODULEAPPS-SESSIONS.md)

Windows x64 10.0.19044, Intel Core i5-12600K, 16 procesorów logicznych, ok. 128 GiB RAM. Aktywny plan zasilania Revision - Ultra Performance. SDK 10.0.403. A pochodzi z 8678193129d1c15c2e33afbd38afa51c73cd29f0. B oznacza lokalny stan po integracji. Identyfikatory to SHA-256 plików w katalogu publikacji, bez podmiany plików produktu.

| Plik | A | B |
|---|---|---|
| inputs.json | fc577fc9275b9ce8d30be799bc5f5b26dca967de259674133cdfa7059617da88 | 2d657460cc481686cbe6f874f29ae4432d423c5624d41ed0f86d5cda53799443 |
| app.json | 5a6ec915ee312878bff8df8c1917c0330df0481a50003e2aafcd676cbc4e615e | 2a108b8669a4b916332f3f95c3dfde7646207e4c3027ec31f27436361f4675d9 |
| lab.json | fbddfd8d0694a7e01dbf336c466ff7fdf10e7f13ffeb77f36a312e6136f986e0 | 119680f76b5d5040f7352958d6e43902b3c60d6a09c68478d2978eabfdd57e56 |

Obie paczki przeszły osiem trybów regresji. Zaufany weryfikator dla A pochodzi z jej źródeł. Wspólny klient pomiarowy AL.SessionProbe został skompilowany z bibliotekami klienta A i nowym kodem pomiarowym. SHA-256 programu to `7276e0c4fbc6d1c1dcc52e8ef5b794cad455824e1298c569846e6a72f6295d7d`. Klient wydania B jest sprawdzany oddzielnie. [Macierz v1](../../../../../tests/Unit/Sessions/AL.Session.Client.Tests/ControlCompatibilityChecks.cs) wiąże publiczne metody z konkretnymi ramkami. Dane CLI i zgody w testach są syntetyczne.

Pierwszy pilot A/A przed integracją dał 24 udane uruchomienia app, ale zbyt szerokie przedziały czasów m.in. dla PowerShell. Dodatkowe scenariusze i docelowa wersja licznika powstały później. Odtwarzamy A z przypiętych plików na obu ramionach po ustabilizowaniu narzędzia. Wyników pilota nie mieszamy z próbą A/B.

W pierwszej próbie pamięci systemowy conhost był uznawany za osierocony proces. W drugiej jedna przerwa przekroczyła 1,5 s i raz początkowe drzewo było jeszcze puste. Win32 Toolhelp pobiera liczbę wątków dla całego drzewa w jednej migawce. Przed pierwszym klientem identyfikujemy do jednego systemowego conhost po ścieżce, rodzicu, PID i czasie urodzenia. Po zamknięciu terminali oczekujemy tego samego drzewa, a po wyjściu hosta również zakończenia conhost. Trzeci pilot pamięci zaliczył wszystkie przebiegi. Do docelowej serii dodano oczekiwanie do 2,5 s na początkowy proces konsoli przy wolnym starcie obrazu. Progi i liczba prób pozostały stałe.
