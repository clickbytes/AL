# Pobranie AL z SoftwareGraph

Z katalogu nadrzędnego uruchom w PowerShell 7

```powershell
git clone --recurse-submodules https://github.com/clickbytes/AL.git
Set-Location AL
git clone --no-checkout https://github.com/ppotepa/ModuleApps.git artifacts/dsModuleApps
git -C artifacts/dsModuleApps checkout --detach 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e
```

Dwa ostatnie polecenia przygotowują osobną kopię ModuleApps 0.3.0 dla kontraktów sesji. Użyj ich tylko wtedy, gdy katalog docelowy jeszcze nie istnieje. Publikacja sprawdza przypięte pliki.

W istniejącej kopii AL użyj `git submodule update --init --recursive` po zmianie wersji projektu. Katalog `tools/SoftwareGraph` wskazuje na konkretny commit [SoftwareGraph](https://github.com/clickbytes/SoftwareGraph). Archiwum ZIP samego AL nie zawiera kodu submodułu.

[Instrukcja budowania](src/Apps/AL.Desktop/README.md) opisuje wymagania Windows x64 i publikację Native AOT. Gotowa paczka lokalna w `artifacts` nie jest częścią repozytorium. Do sprawdzenia źródeł i danych bez tej paczki użyj `python -B tools/r02/verify.py --archive` zgodnie z [instrukcją testów](tools/r02/README.md).
