# IT-0003 · Devolutions Core i XTerm.NET

2026-12-18 · **PASS dla obu parserów w zakresie [planu](plan.md)**. Bezpośrednie odwołanie do `Devolutions.Terminal.Core.dll` wystarczyło do odtworzenia nagrań w konsoli .NET 10 bez uruchamiania Avalonia, warstwy renderowania i transportu. [Lista referencji Core](attempt-01/03-references.log) zawiera wyłącznie zestawy System.*. Pełny pakiet [Devolutions.Terminal.Control 2027.1.0](https://www.nuget.org/packages/Devolutions.Terminal.Control/2027.1.0) deklaruje dodatkowe zależności. Nie publikowano projektu odwołującego się do całego pakietu przez PackageReference.

## Metoda i zakres

[Pobrane archiwum](attempt-01/00-download.log) ma [oczekiwany SHA-256, wersję, licencję MIT i commit](attempt-01/01-info.log). [Weryfikacja podpisu NuGet.org](attempt-01/02-signature.log) zwróciła 0. Dla XTerm.NET 3.0.3 wykorzystano [sprawdzoną paczkę z wcześniejszej próby](../vt/results.md). [Skrypt](run.ps1) sprawdza SHA-256 obu archiwów przed użyciem. Każdy wariant kompiluje te same źródła z jedną referencją DLL i właściwą gałęzią [adaptera](src/Screen.cs). [Manifest](attempt-01/12-manifest.log) obejmuje wejścia, źródła i DLL. Żaden wariant nie korzystał z wewnętrznych API.

[Próby syntetyczne](src/Program.cs) sprawdziły dekodowanie bajtów UTF-8 przez oba silniki, SGR 31 i reset, przełączenie ekranu 1049 z powrotem oraz resize z zapisem w nowym rogu. [Odtwarzacz](src/Recording.cs) użył tych samych [dwóch](../al/pty-01.json) [nagrań](../al/pty-02.json) co wcześniejsza próba XTerm.NET. Uwzględnił punkty resize z Steps. Każdy wariant miał 22/22 widocznych znaczników w oczekiwanych krokach. W każdym kroku wynik podania całego odcinka był zgodny z podaniem po jednym bajcie. Stan końcowy sprawdzono też po podaniu dwóch bloków rozdzielonych wyłącznie resize.

[Porównanie](attempt-01/08-compare.log) dało 33 identyczne wiersze dla każdej z czterech kombinacji. Obejmują sześć wierszy prób syntetycznych, 22 obserwacje, cztery stany końcowe i status. Skrót porównawczy liczymy z wymiarów, pozycji kursora, rodzaju bufora i tekstu widocznych wierszy po usunięciu końcowych odstępów. Jest węższy niż w pierwszej próbie XTerm.NET. Kolor sprawdzono osobno na sekwencji SGR. [Kontrola ujemna](attempt-01/09-invalid.log) zmieniała oczekiwany znacznik startowy PS. [Devolutions AOT](attempt-01/10-invalid-dev.log) i [XTerm.NET AOT](attempt-01/11-invalid-xt.log) wykryły brak przy 57 B i zwróciły kod 1.

## Koszt pojedynczej publikacji win-x64 Release

| Silnik | Wariant i log | Czas publish bez restore | Pliki publikacji bez PDB |
|---|---|---:|---:|
| Devolutions Core | [managed](attempt-01/04-dev-managed.log) | 935 ms | 439 033 B |
| Devolutions Core | [AOT](attempt-01/05-dev-aot.log) | 4490 ms | 2 575 872 B |
| XTerm.NET | [managed](attempt-01/06-xt-managed.log) | 884 ms | 524 458 B |
| XTerm.NET | [AOT](attempt-01/07-xt-aot.log) | 3978 ms | 2 798 080 B |

Brak ostrzeżeń kompilacji, w tym IL. Oba warianty managed wymagają współdzielonego runtime. Różnica 222 208 B na korzyść Devolutions AOT dotyczy tylko tej próby po przycięciu kodu. Pojedyncze czasy z lokalnymi pamięciami podręcznymi nie pozwalają ocenić wydajności parserów.

**Decyzja.** Zachować Core jako kandydata do IT-0008. Przed przyjęciem ustalić trwały sposób pozyskania samej biblioteki i aktualizacji jej zależności, następnie porównać koszty odwzorowania komórek w rendererze. Wynik nie rozstrzyga zachowania całego Control, poprawności wszystkich trybów VT ani stabilności API.

## Odtworzenie

Uruchomić z katalogu AL w PowerShell 7 z narzędziami [IT-0001](../../IT-0001/al/environment.md) i lokalną pamięcią pakietów SDK oraz AOT jak po IT-0002. Poniższe dwa pobrania można zastąpić istniejącymi archiwami. Skrypt tworzy świeży katalog każdego wariantu w TEMP. Restore ma tylko lokalne źródło i pamięć pakietów, a publish używa `--no-restore`. Nie zmieniano konfiguracji sieci hosta.

~~~powershell
$dev = "$env:TEMP\devolutions.terminal.control.2027.1.0.nupkg"
$xt = "$env:TEMP\xterm.net.3.0.3.nupkg"
rtk proxy curl.exe -fsSLo $dev https://api.nuget.org/v3-flatcontainer/devolutions.terminal.control/2027.1.0/devolutions.terminal.control.2027.1.0.nupkg
rtk proxy curl.exe -fsSLo $xt https://api.nuget.org/v3-flatcontainer/xterm.net/3.0.3/xterm.net.3.0.3.nupkg
$scriptPath = "docs/evidence/IT-0003/vt-alternative/run.ps1"
$trial = [guid]::NewGuid().ToString()
foreach ($engine in 'Devolutions.Terminal.Core','XTerm.NET') {
    $pkg = if ($engine -eq 'XTerm.NET') { $xt } else { $dev }
    foreach ($mode in 'managed','aot') {
        rtk proxy pwsh -NoProfile -File $scriptPath -Trial $trial -Engine $engine -Mode $mode -Package $pkg
        if ($LASTEXITCODE) { throw "$engine $mode" }
    }
}
~~~
