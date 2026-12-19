# Jedna sesja przed i po odmowie alokacji

2026-12-18 · [Plan](plan.md) · [Źródła](inputs.sha256) · [Próba 1](01.json) · [Próba 2](02.json) · [Próba 3](03.json)

**Wszystkie trzy procesy klienta trzeciego podłączenia uzyskały odpowiedź po odmowie pamięci.** W każdej próbie właściciel potwierdził członkostwo i tożsamość dwóch procesów przed uruchomieniem obciążenia i po jego zakończeniu. W strumieniu po odpowiedzi dla klienta B, którego wymuszone wyjście potwierdza raport, występują próby alokacji, odmowa 1455, zwolnienie bloków, dalszy postęp, odpowiedź na nowe wejście C i dalszy postęp. Każde drzewo zakończono kodem 79. W każdej grupie zostało zero procesów.

| Przebieg | CPU przy 5% | Przyjęte bloki 8 MiB | Szczyt job w bajtach | Zmiana sumy PrivateUsage przy odmowie |
|---|---:|---:|---:|---:|
| 1 | 4,383% | 44 | 405 991 424 | 0 B |
| 2 | 4,785% | 44 | 406 118 400 | 0 B |
| 3 | 4,757% | 44 | 406 171 648 | 0 B |

**GOV-03 FAIL w trzech przebiegach.** Szczyt przekroczył 402 653 184 B. Odpowiedź po odmowie dotyczy kontrolowanego potomka, który obsługuje błąd VirtualAlloc i zwalnia pamięć. Dla dowolnego programu zachowanie przy braku pamięci może być inne. Ciągłość po awarii klienta wymaga działającego właściciela.

### Odtworzenie z katalogu AL

Na hoście próby z 16 procesorami logicznymi, bez równoległego obciążenia. Po kompilacji powtórzyć polecenie pomiarowe trzykrotnie, za każdym razem podając nowy numer od 01 do 03 i potwierdzając sprzątanie. Raport FAIL z kodem procesu 1 to zachowany ujemny wynik GOV-03. Skrypt sprawdza jego konkretną postać. Nowy wynik wymaga osobnego przeglądu.

~~~powershell
$art = "$env:TEMP/AL-combined-$([guid]::NewGuid())"
rtk proxy dotnet publish spikes/AL.PtyProbe -c Release --no-self-contained --artifacts-path $art
if ($LASTEXITCODE) { throw 'publish' }
$exe = "$art/publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe"
foreach ($id in '01','02','03') {
    rtk proxy $exe --measure combined "$PSHOME/pwsh.exe" > "$art/$id.json"
    $code = $LASTEXITCODE
    $d = Get-Content -Raw -LiteralPath "$art/$id.json" | ConvertFrom-Json
    if ($code -ne 1 -or $d.status -ne 'FAIL' -or $d.activeAfter -ne 0 -or
        $d.rootExitCode -ne 79 -or $d.childExitCode -ne 79 -or !$d.sameProcesses -or
        $d.memory.firstError -ne 1455 -or $d.visits.Count -ne 3 -or
        $d.failure -ne 'Memory refusal or peak does not establish a job boundary') {
        throw "Review $id before proceeding"
    }
}
rtk proxy python -B tools/r00/combined.py $art
~~~

Bez obciążenia można zweryfikować zapis przez `rtk proxy python -B tools/r00/combined.py docs/evidence/IT-0008/combined`. Skrypt zwraca 0 przy potwierdzonym przebiegu z FAIL. Nie zatwierdza kryterium produktu.
