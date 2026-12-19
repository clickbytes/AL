# IT-0008 · VT · zawijanie wierszy i znaki Unicode

2026-12-18 · **Powtórzenie IT-0003 PASS. Nowa próba polityki AL częściowa.** Devolutions Core spełnił 6 z 8 kryteriów, XTerm.NET 4 z 8. Oba silniki odtworzyły wszystkie badane stany identycznie dla wejścia w całości i po jednym bajcie. W każdym silniku publikacje managed i Native AOT dały zgodne wyniki.

**Rekomendacja do dalszej próby:** sprawdzić Devolutions Core za adapterem AL. W tych danych lepiej zachował tekst podczas zwężania aktywnego wiersza. Zanim zostanie przyjęty, rozstrzygnąć obsługę pustej kolumny przed szerokim znakiem i sprawdzić, czy silnik odróżnia dopełnienie od spacji wpisanej przez użytkownika. Nie usuwać odstępów bez takiego rozróżnienia.

## Odtworzenie i wejścia

[Plan](plan.md) i [jego skrót](attempt-01/plan.sha256) zapisano przed serią. [Host](attempt-01/13-host.log) to ten sam Windows 10 x64, SDK 10.0.403. Kolejne publikacje wykonywano w nowo utworzonych katalogach TEMP z kopiami źródeł, bez wcześniejszego bin i obj. Zostały użyte lokalne pakiety SDK i AOT oraz zweryfikowane skrótami archiwa z [IT-0003](../../IT-0003/vt-alternative/results.md). Nie użyto drugiego komputera. [Manifest](manifest.json) zawiera wejścia, skrypty i logi. Badano bezpośrednią referencję DLL z paczek XTerm.NET 3.0.3 i Devolutions.Terminal.Control 2027.1.0, bez ładowania GUI.

Najpierw ponowiono cztery pierwotne próby i oba nagrania ConPTY na niezmienionym kodzie porównawczym. [Kontrola](attempt-01/12-baseline.log) potwierdziła zgodność 33 wierszy wynikowych dla każdego wariantu z IT-0003. Logi obejmują [Devolutions managed](attempt-01/00-dev-managed.log), [Devolutions AOT](attempt-01/01-dev-aot.log), [XTerm.NET managed](attempt-01/02-xt-managed.log) i [XTerm.NET AOT](attempt-01/03-xt-aot.log).

## Nowe przypadki

[Kod próby](../../../../spikes/AL.VtCases/Program.cs) zapisał 17 stanów w dwóch podziałach strumienia dla każdej z czterech publikacji, razem 136 zrzutów. **Kod procesu 0 oznacza zebranie danych.** Wynik kryteriów podaje osobny [weryfikator](../../../../spikes/AL.VtCases/check.py) i [raport rozbieżności](attempt-01/report.json). Uwzględniono każdy widoczny znak i jego szerokość, położenie kursora, puste miejsca i kontynuacje. W [adapterze](../../../../spikes/AL.VtCases/Screen.cs) kontynuacja jest odczytywana z flagi w Core lub przez zerową szerokość w XTerm.NET. Do porównania z oczekiwaniem normalizowano tekst do NFC i uznawano pojedynczą spację, NUL oraz brak treści za puste miejsce. Oryginalne wartości są w logach. Porównanie podziałów i wersji publikacji korzysta z surowych wartości.

| Przypadek | Devolutions Core | XTerm.NET |
|---|---|---|
| wide, combining, astral | PASS 3/3 | PASS 3/3 |
| hard, granica CR LF | PASS | PASS |
| ascii, mark | PASS 2/2 | Przy zwężeniu zniknęło ghi. Po poszerzeniu nadal brakowało tych znaków, kursor pozostał w (5,0). |
| edge, zwężenie i powrót | Po poszerzeniu została pusta kolumna przed 界, kursor (10,0). | Na prawej krawędzi pozostał znak 界 bez kontynuacji. Zniknęło fg. |
| wrap, zawinięcie na starcie | Po poszerzeniu dodatkowa pusta kolumna przed 界. | Przy poszerzeniu pozostały dwa wiersze z kursorem (4,1). |

Pełne dane komórek są w [Core managed](attempt-01/04-dev-managed.log), [Core AOT](attempt-01/05-dev-aot.log), [XTerm.NET managed](attempt-01/06-xt-managed.log) i [XTerm.NET AOT](attempt-01/07-xt-aot.log). Nie odnotowano ostrzeżeń kompilacji, w tym IL. Logi opisują stan logiczny siatki, bez oceny wyświetlania, czcionek i kosztu renderowania.

## Dlaczego wyniki się różnią

[Dodatkowe przypadki](diagnostic.md) zaprojektowano po pierwszym pomiarze. Nie wpływają na wynik punktowy. Badano po jednej porcji danych w managed.

- [XTerm.NET](attempt-01/09-xt-managed.log) zachował końcówkę po CR LF, ale utracił ją po samym CR. [Druga kontrola](attempt-01/11-xt-managed.log) użyła ustawiania pozycji kursora bez LF. Gdy kursor znajdował się w drugim wierszu w chwili zwężania, tekst pierwszego wiersza został ponownie zawinięty i odtworzony. Powrót kursorem do pierwszego wiersza przed zwężeniem przywrócił utratę końcówki. Wynik zależy od położenia kursora w chwili resize.
- [Devolutions Core](attempt-01/08-dev-managed.log) odtworzył napisy z czterema i sześcioma znakami przed 界. Przy pięciu znakach w sześciokolumnowym wierszu pozostaje jedna kolumna, w której znak szerokości 2 nie mieści się. Po poszerzeniu Core nadal zachował tę pustą kolumnę. [Ustawianie kursora](attempt-01/10-dev-managed.log) nie zmieniło tego wyniku.

To opis obserwacji, bez przypisania przyczyny konkretnym instrukcjom wewnętrznym biblioteki. Kryteria zawijania są założeniami próby AL. Nie stwierdzono naruszenia standardu VT.

## Powtórzenie z katalogu AL

PowerShell 7 z archiwami zapisanymi w TEMP w IT-0003. W razie braku archiwów użyć [poleceń pobierania](../../IT-0003/vt-alternative/results.md). Wskazać zmiennym ścieżki faktycznie zapisanych paczek. Skryptów nie uruchamiać jednocześnie z próbami CPU.

~~~powershell
$dev = "$env:TEMP\AL-VTAlt0003\devolutions.terminal.control.2027.1.0.nupkg"
$xt = "$env:TEMP\AL-VT0003\xterm.net.3.0.3.nupkg"
$trial = [guid]::NewGuid().ToString()
$outDir = New-Item "$env:TEMP\AL-VT-log-$trial" -ItemType Directory
$probe = "spikes/AL.VtCases"
$old = "docs/evidence/IT-0003/vt-alternative/run.ps1"
$i = 4
foreach ($engine in 'Devolutions.Terminal.Core','XTerm.NET') {
    $pkg = if ($engine -eq 'XTerm.NET') { $xt } else { $dev }
    $id = if ($engine -eq 'XTerm.NET') { 'xt' } else { 'dev' }
    foreach ($mode in 'managed','aot') {
        rtk proxy pwsh -NoProfile -File $old -Trial $trial -Engine $engine -Mode $mode -Package $pkg
        if ($LASTEXITCODE) { throw "baseline $engine $mode" }
        $log = "$outDir\0$i-$id-$mode.log"
        rtk proxy pwsh -NoProfile -File "$probe/run.ps1" -Trial $trial -Engine $engine -Mode $mode -Package $pkg > $log
        $code = $LASTEXITCODE
        Add-Content -LiteralPath $log -Value "Exit $code | replay"
        if ($code) { throw "$engine $mode" }
        $i++
    }
    rtk proxy pwsh -NoProfile -File "$probe/run.ps1" -Trial "$trial-diag" -Engine $engine -Mode managed -Package $pkg -Diagnostic
    rtk proxy pwsh -NoProfile -File "$probe/cursor.ps1" -Trial "$trial-cursor" -Engine $engine -Package $pkg
}
rtk proxy python "$probe/check.py" $outDir.FullName
~~~
