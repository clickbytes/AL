# R02 · kontrola i odtwarzanie

[Terminal dla użytkownika](../../src/AL.Desktop/README.md) · [Raport](../../docs/evidence/IT-0011/results.md) · [Protokół wydajności](../../docs/evidence/IT-0011/perf/plan.md)

## Sprawdzenie istniejących danych

PowerShell 7 z katalogu AL, Python 3.11+ z psutil na Windows x64, RTK. Uruchamiaj każde polecenie osobno i sprawdzaj $LASTEXITCODE. Kontrola odczytuje pliki oraz kopiuje źródła do katalogu tymczasowego. Nie otwiera okna ani nie uruchamia gościa.

~~~powershell
rtk proxy python -B tools/r02/verify.py
rtk proxy python -B tools/r02/verify.py --app artifacts/IT-0011/app
rtk proxy python -B tools/r02/verify_endurance.py
rtk proxy python -B tools/r02/summarize.py
rtk proxy python -B tools/r02/echo_blocks.py
rtk proxy python -B tools/r02/test_verify_sessions.py
rtk proxy python -B tools/r02/test_replay.py
rtk proxy python -B tools/r02/test_detach_review.py
~~~

Pierwsza komenda sprawdza RC06 i porównuje bieżące źródła z wejściami kompilacji, a druga dodatkowo wymaga gotowego katalogu app. Przekazanie SoftwareGraph zawiera materiały do pierwszej komendy. Pliki wykonywalne pozostają lokalne. Flaga `--functional` pomija długie odłączenie i końcowe T10/P10. Po zmianie kodu `--archive` pozwala zbadać spójność historycznych zapisów bez potwierdzania zgodności z aktualnym źródłem. Komenda verify_endurance porównuje również pomocnicze RC02 i cichą sesję. Testy błędnych danych używają kopii.

## Nowa próba funkcjonalna

Wymagania kompilacji i pobranie odpowiedniej biblioteki Core opisano w [instrukcji budowania](../../src/AL.Desktop/README.md). Ustaw $package na ścieżkę wskazanego tam archiwum lub DLL. W katalogu docelowym nie mogą istnieć dane poprzedniej próby. Do uruchomienia programów potrzebna jest interaktywna sesja Windows. Testy posługują się własnymi losowymi identyfikatorami. Przebiegi crash i owner przerywają odpowiednio testowe okno i testowy proces właściciela.

~~~powershell
$stage = Join-Path $env:TEMP ("AL-R02-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/publish.py $stage --core $package --tests
if ($LASTEXITCODE) { throw 'build' }
$lab = Join-Path $stage lab
rtk proxy python -B tools/r02/desktop.py "$stage/app" "$stage/probe.json" probe
rtk proxy python -B tools/r02/probe.py $lab terminal
rtk proxy python -B tools/r02/probe.py $lab ownership
rtk proxy python -B tools/r02/probe.py $lab channels
rtk proxy python -B tools/r02/admission.py $lab
rtk proxy python -B tools/r02/two_windows.py $lab "$stage/pair"
rtk proxy python -B tests/Integration/WindowRecovery/run.py $lab
foreach ($mode in 'normal','crash','update','owner') {
    rtk proxy python -B tools/r02/lifecycle.py $lab "$stage/$mode" $mode
    if ($LASTEXITCODE) { throw $mode }
}
rtk proxy python -B tools/r02/isolation.py $lab "$stage/isolation"
rtk proxy python -B tools/r02/idle_race.py $lab "$stage/expiry"
rtk proxy python -B tools/r02/lifecycle.py $lab "$stage/long" update --seconds 3600
~~~

Paczka app obsługuje zwykły terminal. Lab rozszerza listę dopuszczonych klientów i zawiera dwa różne obrazy Desktop. Comparison służy wyłącznie do kontrolowanego porównania bez limitu CPU. WindowRecovery buduje osobny Desktop ze zdarzeniami testowymi w kopii. Zachowaj katalog wskazany przez stage w wyniku. [Porównanie publikacji](../../docs/evidence/IT-0011/build/reproduction.md) wyjaśnia, dlaczego odbudowa może mieć inny skrót EXE. Nie zastępuj archiwalnych manifestów.

## Powtórzenie pomiarów

Dostęp do zarchiwizowanych wyników nie wymaga binariów. Aby powtórzyć próby na tej samej publikacji, potrzebujesz oryginalnego katalogu $stage z app.json, lab, comparison, ich manifestami oraz ścieżki $witness do przypiętego FrameWitness.exe. Sprawdź [identyfikatory](../../docs/evidence/IT-0011/perf/protocol.json). Wymagane są działający Windows Sandbox i obsługa Windows Graphics Capture. Skrypt nie włącza tych funkcji.

~~~powershell
$trial = Join-Path $env:TEMP ("AL-measure-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/measure.py $stage $witness T10 --trial $trial
if ($LASTEXITCODE) { throw 'T10' }
rtk proxy python -B tools/r02/measure.py $stage $witness P10 --trial $trial
if ($LASTEXITCODE) { throw 'P10' }
rtk proxy python -B tools/r02/summarize.py --trial $trial --save
rtk proxy python -B tools/r02/echo_blocks.py --trial $trial --save
~~~

Opcja --trial uruchamia krótką próbę z nowymi plikami. Opcja --save tworzy nowy summary.json lub blocks.json w zależności od uruchomionego narzędzia. Bez niej narzędzie przelicza dane i porównuje z istniejącym podsumowaniem. Przykład kontroli zakończonej kalibracji to `rtk proxy python -B tools/r02/summarize.py --trial docs/evidence/IT-0011/calibration/windows-01`. Pełna seria IT-0011 ma zarezerwowane przedziały UTC i jednokrotny zapis. Kolejny kandydat wymaga osobnego protokołu, nowych ścieżek, aktualizacji identyfikatora oraz skrótów narzędzi. Nie uruchamiaj historycznego harmonogramu na nowym buildzie.
