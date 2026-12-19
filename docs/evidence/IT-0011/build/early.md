# K7 · pierwsza para Native AOT

18 grudnia 2026 UTC, koordynator po K6 i próbach T6 oraz P6. Windows x64, .NET 10. Użyto oddzielnych katalogów artefaktów i [przypiętego silnika](../pty/results.md).

```powershell
rtk proxy dotnet publish src/AL.SessionHost -c Release -r win-x64 -p:PublishAot=true -p:IlcTreatWarningsAsErrors=true "-p:CorePath=$core" --artifacts-path $aot01
rtk proxy dotnet publish src/AL.Desktop -c Release -r win-x64 -p:PublishAot=true -p:IlcTreatWarningsAsErrors=true -p:RestoreLockedMode=true --artifacts-path $aot02
```

[Host](early-host-aot.log) i [Desktop](early-desktop-aot.log) ukończyły się z kodem 0. Po skopiowaniu plików publikacji bez PDB do jednego nowego katalogu dodano [session.images](early-session.images.txt). Uruchomiono AL.Desktop.exe kolejno z argumentami `--self-test self-test.json` i `--probe probe.json`. Oba kody 0. [Kontrola pikseli](early-self-test.json) przeszła. [Obie powłoki](early-probe.json) zwróciły oczekiwane znaczniki w odrębnych sesjach tej samej generacji. Komendy celowo rozdzielają tekst znacznika. Czasy dotyczą wywołania rysowania po wysłaniu polecenia. Wyniki wstępne przed zmianą katalogu startowego. Nie zastępują PERF-05 ani końcowej publikacji.
