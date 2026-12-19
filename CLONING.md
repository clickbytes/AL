# Pobranie AL z SoftwareGraph

Z katalogu nadrzędnego uruchom w PowerShell 7

```powershell
git clone --recurse-submodules https://github.com/clickbytes/AL.git
Set-Location AL
```

W istniejącej kopii AL użyj `git submodule update --init --recursive` po zmianie wersji projektu. Katalog `tools/SoftwareGraph` wskazuje na konkretny commit [SoftwareGraph](https://github.com/clickbytes/SoftwareGraph). Archiwum ZIP samego AL nie zawiera kodu submodułu.

[Instrukcja budowania](src/AL.Desktop/README.md) opisuje wymagania Windows x64 i publikację Native AOT. Gotowa paczka lokalna w `artifacts` nie jest częścią repozytorium. Do sprawdzenia źródeł i danych bez tej paczki użyj `python -B tools/r02/verify.py` zgodnie z [instrukcją testów](tools/r02/README.md).
