# Odtworzenie próby łączonej

[Plan](plan.md) · [Pierwotne wejścia STALE](inputs.sha256) · [Projekt](../../../../spikes/AL.CombinedCommitProbe/)

Po [korekcie walidacji](revision.md) obowiązuje [38 wejść](revised.sha256). Wykonano 10 testów offline, w tym regresje pięciu kontrprzykładów recenzenta. Kod C# i publikacja bez zmian. Pierwotne przekazanie poniżej jest archiwalne.

Stan przygotowania, 14:49 UTC. Publikacja Release win-x64 zakończona bez błędów. SHA-256 DLL przygotowanej do próby `0f98baf7136d395cbf315b255ef2b0b6b3a2566798575731b76644e272832bd4`. Sześć testów offline przeszło. Dane wejściowe testów są łączone w pamięci z wcześniejszych nagrań group-01 i IT-0008. W tych testach celowo dodano powtórki wierszy i kontrolowane błędy. Wynik nie dowodzi działania wspólnej sesji ani startowego cleanup na żywo.

## Bez obciążenia badawczego

Uruchomić z katalogu AL w PowerShell. Zachować bajty źródeł tak jak przy prerejestracji. Drugie polecenie publikuje do TEMP i nie uruchamia programu.

```powershell
rtk proxy python -B spikes/AL.CombinedCommitProbe/test_offline.py -v
rtk proxy dotnet publish spikes/AL.CombinedCommitProbe -c Release --no-self-contained --artifacts-path "$env:TEMP/AL-combined-commit-01"
```

## W oknie uzgodnionym po recenzji

Program odrzuca zmianę wejść i nie nadpisuje katalogu serii. Jedno polecenie wykonuje kolejno startup-stop, kontrolę i trzy próby do odmowy. Powtórzenie po przeglądzie wymaga nowej nazwy katalogu. Zatrzymanie serii wymaga przeglądu częściowych danych.

```powershell
rtk proxy python -B spikes/AL.CombinedCommitProbe/run.py "$env:TEMP/AL-combined-commit-01/publish/AL.CombinedCommitProbe/release_win-x64/AL.CombinedCommitProbe.exe" docs/evidence/IT-0008C/combined/combined-01
```

Oczekiwany kod procesu w startup-stop wynosi 1 przy dokładnym błędzie wstrzykniętym przed wznowieniem. Kod 0 w pozostałych sesjach oznacza zebranie danych i kontrolowane zakończenie. Kod klienta b ma być różny od zera. Każdy JSON powinien zawierać identyfikatory i czasy utworzenia, ustawienia, stream i wynik stop. Pełne przebiegi zawierają też session.checks, session.visits, session.cpu, packets i points. Pole observed w potwierdzeniu klienta jest echem metadanych przekazanych przez właściciela. Niezależnie od tego właściciel weryfikuje odpowiedź PTY i stan procesów na utrzymywanych uchwytach.

## Późniejsze przeliczenie z dysku

```powershell
rtk proxy python -B spikes/AL.CombinedCommitProbe/audit.py docs/evidence/IT-0008C/combined/combined-01
```

Audyt sprawdza SHA-256 dwunastu plików danych i wejść oraz porównuje wynik z summary.json. Wypisuje tryb, średnią CPU i ocenę tej części GOV-01, ciągłość SESS-01, liczbę przyznanych bloków, ocenę wariantu A v2, oddzielną ocenę historyczną i surowy szczyt. Brak lub błąd danych może zatrzymać audyt, co wymaga ręcznego przeglądu. Kod 0 audytu oznacza zgodność zapisu z obliczeniami, także gdy odtworzono FAIL. Zapis nie rozstrzyga zachowania arbitralnego programu przy odmowie, trwałości po utracie właściciela ani poprawności transportu produktu.
