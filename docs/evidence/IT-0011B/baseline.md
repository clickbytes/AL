# IT-0011B B0 · RC06 i próba interfejsu IT-0011C

19 grudnia 2026. Windows 10 x64 19044, 16 procesorów logicznych, Python 3.14.7, SDK .NET 10.0.403. HEAD przy pomiarze `b89d6784c4df10c170dab2042596da2d8b0b002f` z lokalnymi zmianami w UI. Próby wykonano na istniejących binariach Native AOT. Wynik B0 obejmuje identyfikację obu paczek, próbę funkcjonalną i krótką serię startową. Pełny pomiar regresji pozostaje otwarty do B4.

## Identyfikacja i weryfikacja

`rtk proxy python -B tools/r02/verify.py --app artifacts/IT-0011/app` zwrócił kod 1 i `STALE inputs`. Lista objęła osiem plików w `src/AL.Desktop/` (README, `CommandPalette.cs`, `PreviewProbe.cs`, `SessionController.cs`, `TerminalWindow.cs`, `TerminalWindow.Commands.cs`, `TerminalWindow.Layout.cs`, `WorkspaceTabs.cs`). `rtk proxy python -B tools/r02/verify.py --archive --app artifacts/IT-0011/app` zwrócił kod 0 i potwierdził archiwalny RC06 `32e2a3f4e68bc0edcd1451d285c24f0494ba4db82ed4763047bb9e0dd44e2396`, w tym zapisane pomiary i czystego gościa. [Historyczne wyniki](../IT-0011/results.md).

Pełny inwentarz każdej paczki `artifacts/IT-0011/app` i `artifacts/IT-0011C/app` jest zgodny z odpowiednim `app.json` (18/18 ścieżek i SHA-256). Różnice obejmują `AL.Desktop.exe`, `AL.SessionHost.exe` i `session.images`. Rozmiar okna wzrósł z 18 804 736 do 18 863 104 B (+58 368 B). [Manifest RC06](../IT-0011/build/rc06/app.json) · [Manifest IT-0011C](../IT-0011C/app.json).

## Próby bieżące

| Pomiar | RC06 | IT-0011C |
|---|---:|---:|
| `--probe` PowerShell + CMD | PASS | PASS |
| `--preview` w kopii lab | — | PASS |
| Cold-process, gotowość CMD, mediana / maksimum ms | 303,32 / 312,68 | 262,26 / 290,24 |
| Pamięć prywatna okna po gotowości, mediana / maksimum MiB | 95,23 / 95,40 | 93,36 / 94,72 |
| RSS okna po gotowości, mediana / maksimum MiB | 72,33 / 72,96 | 72,99 / 73,46 |
| Odczyty gotowości / GPU | 3/3 / 3/3 | 3/3 / 3/3 |

Czasy gotowości w kolejności startów wyniosły 312,6830, 264,4119 i 303,3236 ms dla RC06 oraz 290,2365, 260,6554 i 262,2647 ms dla IT-0011C.

Każda zakończona próba zwróciła kod 0. `desktop.py probe` sprawdza dwie powłoki, dwa identyfikatory sesji i jedną generację właściciela. Wynik `preview` obejmuje zapis PNG po wbudowanej próbie IT-0011C. [Zakres próby interfejsu](../IT-0011C/results.md).

Każda seria obejmuje trzy starty z nowym GUID i właścicielem od chwili tuż przed uruchomieniem procesu do narysowania promptu CMD z prawem pisania. Najbliższa ranga dla p95 przy trzech próbach daje maksimum. Najpierw wykonano RC06, następnie IT-0011C, bez resetu cache i bez losowania kolejności. Uruchomienie preview rozpoczęto przed otrzymaniem podsumowania drugiej serii. Okno próby nie zakłada wyłączności sprzętu. Obserwacje nie rozstrzygają wpływu zmian na wydajność. Pamięć zmierzono po starcie, więc PERF-02 po stabilizacji wymaga osobnego przebiegu.

## Odtworzenie

Z katalogu repozytorium dla każdego `$case` (`IT-0011`, `IT-0011C`) i nowego `$out`:

```powershell
rtk proxy python -B tools/r02/desktop.py "artifacts/$case/app" "$out/$case-probe.json" probe
rtk proxy python -B tools/r02/startup.py "$out/$case-lab" "$out/$case-cold" cold-process --count 3
rtk proxy python -B tools/r02/desktop.py "$out/IT-0011C-lab" "$out/IT-0011C-preview.png" preview
```

Kopie `$out/$case-lab` tworzy się z paczek `app`, dodając do każdej wyłącznie `AL.SessionProbe.exe` i `TerminalFixture.exe` o skrótach z [manifestu RC06 lab](../IT-0011/build/rc06/lab.json). Do próby użyto plików z `%TEMP%\AL-CG00-q90l_u3f\Iteration11\rc06\lab` po sprawdzeniu obu skrótów. Bezpośrednie próby startu z paczek `app` zostały odrzucone przez wbudowaną kontrolę `test_bundle`. Skrypt zwrócił kod 1, `start_deadline` i zero próbek dla każdej paczki. Po przygotowaniu kopii powtórzono próbę w nowych katalogach. Surowe dane, w tym odrzucone przebiegi, zapisano w `%TEMP%\AL-B0-f0d1d835-8644-4af3-9ef5-8e8a4eb83643`.

W B4 porównać zamrożone paczki tym samym protokołem dla gotowości cold/warm, stabilizacji pamięci i klatek WGC z zachowaną ochroną CPU. Raportować p95 i ogon opóźnień. Archiwalny RC06 odnotował odpowiednio p95 313,53 / 277,47 ms dla cold/warm, maksimum 98,09 MiB pamięci prywatnej okna po stabilizacji i p95 42,72 ms do WGC z ochroną 5% CPU przy maksimum 625,01 ms. Świeży profil w Sandbox oraz pełny test kart, palety i własności sesji w dwóch oknach pozostają osobnymi scenariuszami odbioru. [Protokół RC06](../IT-0011/perf/plan.md) · [Wyniki RC06](../IT-0011/perf/results.md).
