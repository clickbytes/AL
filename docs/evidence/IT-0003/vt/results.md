# IT-0003 · AL/01 · XTerm.NET bez UI

2026-12-18 · **PASS w zakresie [planu](plan.md)**. Opublikowane EXE managed oraz Native AOT win-x64 na [SDK 10.0.403](attempt-03/16-sdk.log) dały te same wyniki czterech prób syntetycznych i odtworzenia dwóch nagrań ConPTY. XTerm.NET można dalej sprawdzać jako parser i model ekranu za adapterem. Wybór silnika i ocena renderera pozostają otwarte.

## Pochodzenie

[Projekt](../../../../spikes/AL.VtProbe/AL.VtProbe.csproj) przypina dokładnie [XTerm.NET 3.0.3](https://www.nuget.org/packages/XTerm.NET/3.0.3). [Metadane paczki](attempt-01/02-info.log) podają net10.0, brak zależności pakietowych i commit `7dd51ba34c6c766c5b62096d746074cf627d2ef1`. Sprawdzono [podpis repozytorium NuGet.org](attempt-01/01-signature.log). SHA-512 zawartości zgadza się z wpisami restore obu wariantów. SHA-256 biblioteki DLL z paczki i z publikacji managed jest identyczny. [Manifest](attempt-03/15-identity.log) zawiera też skróty wejść, EXE, źródeł i plików licencyjnych. [NuGet Audit](attempt-03/17-audit.log) nie wypisał ostrzeżeń w tym przebiegu.

Paczka zawiera [LICENSE, MIT](https://github.com/tomlm/XTerm.NET/blob/7dd51ba34c6c766c5b62096d746074cf627d2ef1/LICENSE) i [THIRD-PARTY-NOTICES.txt](https://github.com/tomlm/XTerm.NET/blob/7dd51ba34c6c766c5b62096d746074cf627d2ef1/THIRD-PARTY-NOTICES.txt) dla xterm.js, wcwidth i libX11 Xcms. Przy dystrybucji uwzględnić oba pliki oraz informację Tektronix w dokumentacji. W próbie badano paczkę z NuGet, bez odtwarzania kompilacji biblioteki ze źródła.

## Wyniki

Pierwsze publikacje [managed](attempt-01/03-managed.log) i [AOT](attempt-01/04-aot.log) ujawniły cztery ostrzeżenia CS8602 w kodzie próby. Dodano [kontrolę obecności wiersza](../../../../spikes/AL.VtProbe/Viewport.cs). Powtórzenie [managed](attempt-02/05-managed.log) i [AOT](attempt-02/06-aot.log) zachowało wyniki. Po dodaniu obsługi nagrań ponowiono publikacje [managed w 1,04 s](attempt-03/03-managed.log) i [AOT w 4,13 s](attempt-03/04-aot.log) z lokalną pamięcią podręczną. Brak ostrzeżeń w ostatniej próbie. Nie wyciszano diagnostyki IL.

| Przypadek | Obserwacja wspólna dla obu EXE |
|---|---|
| Fragmentacja UTF-8 | XTerm.NET dekodował bajty bezpośrednio przez Write. Całość i porcje jednobajtowe dały Ażółć, kursor (5,0). |
| SGR | R miało indeks 1 w Palette16, N po resecie miało kolor domyślny. |
| DECSET/DECRST 1049 | Potwierdzono aktywny bufor alternatywny z ALT, następnie powrót do MAIN. |
| Resize | Zachowane A i zapisane Z w przeciwległych rogach po zmianie 20×5 na 30×8. |
| [Nagranie 01](../al/pty-01.json) | 544 B PS, 888 B TUI. Po 11/11 widocznych znaczników w [managed](attempt-03/07-managed-01.log) i [AOT](attempt-03/08-aot-01.log). |
| [Nagranie 02](../al/pty-02.json) | 547 B PS, 888 B TUI. Po 11/11 w [managed](attempt-03/09-managed-02.log) i [AOT](attempt-03/10-aot-02.log). |

[Odtwarzacz](../../../../spikes/AL.VtProbe/ConPtyRecording.cs) podawał wyłącznie bajty wyjścia i stosował resize na granicy OutputBytes. PS przechodził z 90×24 do 105×30, a TUI z 80×25 do 100×28. W każdym nagraniu sprawdzono 6 znaczników PS i 5 TUI. Przy każdym znaczniku zgadzały się skróty stanu po kroku i po porcjach jednobajtowych. Na końcu zgadzał się również wynik dla dwóch pełnych bloków rozdzielonych resize. [Porównanie](attempt-03/11-compare.log) potwierdziło zgodność wyjść managed z AOT dla odpowiadających sobie nagrań.

**Kontrola ujemna.** W [kopii nagrania 01](attempt-03/12-mutant.log) zmieniono tylko oczekiwany znacznik startu PS. Przy 57 B zarówno [managed](attempt-03/13-invalid-managed.log), jak i [AOT](attempt-03/14-invalid-aot.log) zgłosiły niewidoczny znacznik i zakończyły się kodem 1 mimo zgodności skrótów.

**Granice wniosku.** Skrót uwzględnia aktywny bufor, pozycję kursora, tekst, szerokość oraz tryby i wartości kolorów komórek bieżącej siatki. Pomija historię, pozostałe atrybuty i obraz rastrowy. Widoczność ciągu w dowolnym wierszu nie rozstrzyga o jego pozycji ani świeżości, zwłaszcza dla powtarzalnego promptu. Próby nie obejmują pełnej zgodności VT, kosztu renderowania ani obsługi niezaufanego wejścia. Następny test powinien objąć szerokie znaki i klastry grafemów przy zwężaniu siatki.

## Odtworzenie z katalogu AL

~~~powershell
$project = "spikes/AL.VtProbe/AL.VtProbe.csproj"
$art = "$env:TEMP\AL-VT0003"
rtk proxy dotnet publish $project -c Release -r win-x64 --self-contained false -p:PublishAot=false --source https://api.nuget.org/v3/index.json --artifacts-path "$art\managed"
rtk proxy dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishAot=true --source https://api.nuget.org/v3/index.json --artifacts-path "$art\aot"
foreach ($mode in "managed","aot") {
    foreach ($id in "01","02") {
        rtk proxy "$art\$mode\publish\AL.VtProbe\release_win-x64\AL.VtProbe.exe" "docs/evidence/IT-0003/al/pty-$id.json"
        if ($LASTEXITCODE) { throw "Replay $mode $id" }
    }
}
~~~
