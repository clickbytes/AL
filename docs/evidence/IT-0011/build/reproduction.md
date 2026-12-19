# K9 · co daje ponowna publikacja

18 grudnia 2026 UTC, koordynator. [Założenia](reproduction-plan.md). Ta sama stacja, drugi katalog ze spacją w nazwie, nowy katalog dla każdej kompilacji, dotnet 10.0.403. Nie wyczyszczono systemowego cache NuGet.

| Zestaw | SHA-256 manifestu app | Wynik |
|---|---|---|
| [RC06](rc06/app.json) | 32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396 | [Zgodność lokalnej paczki](../review/portable-02.log) oraz [test powłok z artifacts](../desktop/portable-probe.json) |
| [RC07](rc07/app.json) | b374dce53c7fda356047f3961cda7f195af23d3923586d424ba940157521f8d4 | [Kontrola manifestu](../review/publish-rc07.log), [powłoki](../desktop/rc07-probe.json) i [testy sesji](../review/replay-rc07.log) |

Zgodne 61/61 wejść. Zgodne 15/18 plików w app. Różne AL.Desktop.exe, AL.SessionHost.exe i wynikająca z nich lista session.images. W lab i comparison różnią się również wygenerowane trzy dodatkowe programy. Oba zestawy mają wcześniejszy i późniejszy klient z różnymi skrótami. Nie ma podmiany plików między uruchomieniami. Oba zestawy ukończyły osobne próby cyklu życia, praw i terminala. W logach sześciu kompilacji na każdą publikację jest kod 0 i włączone traktowanie ostrzeżeń jako błędów.

Nagłówek PE zawiera zmienny czas kompilacji. Oba generowane EXE zawierają także lokalną ścieżkę do PDB, choć sam plik PDB nie jest kopiowany. Paczka RC06 jest przeznaczona do pracy lokalnej. Przed dystrybucją poza własną stację usunąć ścieżkę przy kompilacji i podpisać dostawę według przyszłej polityki. Nie wyciągać wniosku, że to jedyne możliwe źródła różnic.

## Próba dalszej poprawy przed publikacją zewnętrzną

W osobnym procesie kompilacji przekazać linkerowi Windows /Brepro i /PDBALTPATH:%_PDB%. Powtórzyć w dwóch nowych katalogach. Wymagać braku lokalnej ścieżki do PDB w wynikowych EXE i osobno ocenić równość bajtów. W razie niezgodności odnotować różnicę. Nie modyfikować wygenerowanych EXE po fakcie. Nie zastępować lokalnego wzorca w trwających testach.

Pierwsza [próba linkera](repeat01.json) usunęła ścieżkę do PDB z obu obrazów i pozostawiła nazwę pliku. Między kompilacjami w AL.SessionHost.exe różniło się 140 bajtów, w AL.Desktop.exe 139. Wcześniejsze pliki pośrednie bin/AL.*.dll również miały różne skróty. Zbadać dodatkowo mapowanie katalogu kompilacji na stały prefiks już na etapie C# i ponownie porównać obie publikacje.

Druga [próba z PathMap](repeat02.json) dała zgodne 18/18 plików app w dwóch nowych katalogach. SHA-256 manifestu obu paczek wyniósł `188fd2c6d7e90e86ff4540b0f591ae38a5da981459c9e383788f8be46723f3b5`. [Narzędzie](../../../../tools/r02/repeat_build.py) ustawia PathMap na katalog roboczy mapowany do /_ i zachowuje oba przełączniki linkera tylko w podprocesie. Sprawdza w obu EXE ścieżkę PDB oraz brak prefiksu katalogu użytkownika i kopii w UTF-8 i UTF-16LE. Pierwsza kopia zaliczyła [test renderowania](../desktop/repeat02-self-test.json) i [test dwóch powłok](../desktop/repeat02-probe.json).

~~~powershell
$dest = Join-Path $env:TEMP ("AL-repeat-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/repeat_build.py $dest
Get-Content (Join-Path $dest replay.json)
~~~

Przyjąć te opcje jako punkt startu następnej publikacji. Kontrolować też listę changed, ponieważ skrypt diagnostyczny zapisuje rozbieżności bez wymuszania niezerowego kodu za samą różnicę. Wynik dotyczy tej samej maszyny i toolchainu. Nie sprawdzono odtworzenia na innym komputerze, odporności na zmianę zależności ani podpisu. Nowy wariant pozostaje eksperymentem bez pełnego zestawu prób RC06.
