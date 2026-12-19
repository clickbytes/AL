# AOT-01 — test natywnego EXE na Windows Sandbox

**PASS w zakresie prototypu** · 2026-12-18 · [Plan](plan.md) · [Diagnoza](diagnostic-plan.md). Ten sam [EXE](../../IT-0002/review-aot.log#L16) z ModuleApps Abstractions uruchomił się na odrębnym, świeżym obrazie Windows Enterprise 19041.6937 x64. W obu udanych sesjach gościa brak polecenia dotnet w PATH, ustawień DOTNET_ROOT, współdzielonego Microsoft.NETCore.App w typowych katalogach i danych o nim w badanych widokach rejestru. Wbudowany Windows PowerShell 5.1 korzysta z .NET Framework. Próba nie wymagała instalacji dodatkowego środowiska w Sandbox.

| Próba | Obserwacja |
|---|---|
| [01](attempt-01/report.json) | CASE_MISMATCH. Dwa wyjścia 2 z invalid_json mimo zgodnego SHA-256. |
| [02 kontrola](attempt-02/default.json) | To samo niepowodzenie. [Pomiar bajtów](attempt-02/input-default.json) wykrył EF BB BF przed wejściem. PowerShell 5.1 otworzył strumień z preambułą UTF-8. Potomek zgłosił stronę kodową 437. |
| [02 po zmianie](attempt-02/report.json) | W tym samym gościu ustawiono jawne UTF-8 bez preambuły w procesie testowym. [Bajty](attempt-02/input-after.json) zgodne z zamierzonym JSON, oba wyniki prawidłowe. |
| [03](attempt-03/report.json) | Nowy gość bez EXE diagnostycznego, 80×24 daje kod 0 i 1920 komórek, 0×24 kod 2 oraz invalid_grid. |

Nie zmieniono EXE, kontraktów ani Test-Standalone.ps1. Pole gate w surowym raporcie pozostaje OPEN, bo sam skrypt nie rozstrzyga o pochodzeniu systemu. Prowadzący sprawdził [dane obrazu](attempt-03/image.json), wersję, identyfikator, skróty oraz odpowiedzi w połączeniu z wcześniejszymi testami managed i AOT. Wynik dotyczy wejścia JSON bez BOM. Nie potwierdza wszystkich kodowań, pełnego hosta ModuleApps ani GUI.

## Powtórzenie

Na hoście z działającą funkcją Windows Sandbox, gdy nie jest otwarta inna sesja. Podać zaufany skrót z manifestu odpowiadającego konkretnej publikacji.

~~~powershell
$exe = 'C:\path\to\AL.AotProbe.exe'
$sha = '60d050e70e2e916a693f2e580f269bb3ee5145c133aef7fd3e13a393db8a207f'
rtk proxy pwsh -NoProfile -File tools/aot-offline/Invoke-Sandbox.ps1 -Exe $exe -ExpectedSha256 $sha -Utf8
~~~

[Launcher](../../../../tools/aot-offline/Invoke-Sandbox.ps1) tworzy katalog TEMP i wczytuje [skrypt gościa](../../../../tools/aot-offline/Guest.ps1) zgodnie z [formatem WSB Microsoft](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file). Sieć, schowek, vGPU i mikrofon są wyłączone. Tylko pusty katalog raportów ma mapowanie do zapisu. Po próbie 01 zaobserwowano chwilowe pozostanie klienta potomnego, kolejne uruchomienia zamykają własne drzewo launchera. Po 03 potwierdzono brak procesów WindowsSandbox i WindowsSandboxClient.

Do diagnostyki opublikować [AL.StdinProbe](../../../../spikes/AL.StdinProbe/) jako AOT win-x64 i przekazać dodatkowo -DiagnosticExe z pełną ścieżką. [Obserwator](../../../../tools/aot-offline/Watch-Input.ps1) wysyła wyłącznie kontrolowany tekst próby. Bez -Utf8 używane jest domyślne kodowanie, które może się różnić między systemami.
