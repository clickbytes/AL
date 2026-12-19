# GOV-02 — ponowny przydział PID

2026-12-18 · [Metoda](plan.md) · [SHA-256 wejść](inputs.sha256) · [Wynik](guard.log)

Windows ponownie użył PID 4056. Poprzedni proces miał FILETIME 134420725224355726 i kod wyjścia 80. Kolejny 134420735209784775 i kod 79. Oba pochodzą z kontrolowanych prób. Sprawdzono rzeczywiste wpisy z dzienników i [warunek współdzielony](../../../../spikes/AL.PtyProbe/ProcessGuard.cs) z [ProcessLease](../../../../spikes/AL.PtyProbe/ProcessLease.cs). Przy odtworzeniu stara para wykonała 0 operacji, aktualna 1. Obcy PID i zakończony proces po 0. Żaden historyczny PID nie służy do otwierania procesu.

~~~powershell
rtk proxy dotnet run --project spikes/AL.IdentityProbe -c Release --artifacts-path "$env:TEMP/AL-id-$([guid]::NewGuid())" -- docs/evidence/IT-0004/al/containment-01.json docs/evidence/IT-0008/memory/pairs/05-A.json
~~~

Recenzent sprawdził statycznie użycie tych samych uchwytów przed operacją i w jej trakcie. Systemowy przydział PID i odtworzenie warunku to dwa oddzielne dowody. Próba z faktyczną starą referencją podczas życia drugiego procesu pozostaje niewykonana. W testach awarii działających procesów przeszłe dane zastępuje wymuszona różnica czasu o 100 ns.
