# IT-0011D D3 · zgodność klientów przy działającym właścicielu

19 grudnia 2026. `tools/r02/lifecycle.py` w trybie `update --seconds 6` zwrócił kod 0. Klient IT-0011B utworzył CMD z fixture pod właścicielem IT-0011D, potwierdził obraz i wyszedł z kodem 0. Po 6,0004 s bez okna klient IT-0011D wznowił tę samą sesję, odzyskał prawo pisania i potwierdził dalszą pracę fixture. [Procedura cyklu życia](../../../tools/r02/lifecycle.py) · [Próby archiwalne](../IT-0011/lifecycle/short.md).

| Obserwacja | IT-0011B przy tworzeniu | IT-0011D po wznowieniu |
|---|---:|---:|
| PID CMD | 5844 | 5844 |
| PID właściciela | 27492 | 27492 |
| Epoka | 1 | 3 |
| Licznik fixture | 3 | 24 |
| Offset | 569 | 851 |
| Prawo pisania | tak | tak |

W obu raportach: sesja `b40ee0ee-0a6d-45b3-a100-fd393d70f351`, generacja `8445ed14-4196-4f91-85ec-c8d24865c680`, czas urodzenia CMD `639332646845809548` i właściciela `639332646841275140`. Skrypt zweryfikował żywotność tego samego CMD, fixture (PID 19676), OpenConsole (PID 21364) i właściciela w czasie odłączenia, a po zamknięciu potwierdził wyjście wszystkich czterech.

## Przygotowanie i odtworzenie

Sprawdzono pełny inwentarz `artifacts/IT-0011B/app` i `artifacts/IT-0011D/lab` względem `app.json` i `lab.json`. Skopiowano lab IT-0011D do nowego katalogu tymczasowego. W kopii umieszczono jego `AL.Desktop.exe` jako `AL.Desktop.Next.exe`, a oryginalną nazwę wypełniono sprawdzonym `AL.Desktop.exe` z `app` IT-0011B. Wywołano standardowe `publish.seal(lab, ['AL.SessionHost', 'AL.Desktop', 'AL.SessionProbe', 'AL.Desktop.Next'])`, po czym zweryfikowano cztery wpisy w `session.images`.

| Obraz w lab | SHA-256 |
|---|---|
| `AL.SessionHost.exe` | `9f5ac17e2d3e7b2b3ea0186fc5c81df6aacde48e947856c9051ee6849102c012` |
| `AL.Desktop.exe` | `cf7bd1af34d2acac1cbfe5ea38cf83c0496493b935e0c2bea113f6c4f709b7f4` |
| `AL.SessionProbe.exe` | `136f6a627686bc432afa0863d3050a4caf65e96b6d936cabd12797795a2f5bb8` |
| `AL.Desktop.Next.exe` | `57986f565e54f25b9902502e1efe8739b6d3a1325e98838c71227be6f7cabbdc` |

```powershell
rtk proxy python -B tools/r02/lifecycle.py "$root/lab" "$root/update" update --seconds 6
$core = (Resolve-Path artifacts/IT-0011D/Devolutions.Terminal.Core.dll).Path
rtk dotnet run --project tests/Unit/AL.SessionHost.Tests -c Release "-p:CorePath=$core"
```

`$root` to nowy katalog z przygotowaną kopią. Surowe raporty `start.json`, `first.json`, `absence.jsonl`, `return.json`, `result.json` i manifest `lab.json` znajdują się w `%TEMP%\AL-D3-354f4177-9652-44ee-9508-fdc2060e10b5`. Testy jednostkowe hosta zwróciły kod 0 z przypiętą biblioteką. Potwierdziły m.in. `unsupported_shell`, `shell_unavailable` i błędne wymiary bez zajmowania miejsca na sesję. Pierwsze wywołanie bez `CorePath` zatrzymało się na wymaganiu kompilacji, przed uruchomieniem testów. [Kod testów](../../../tests/Unit/AL.SessionHost.Tests/Program.cs).

Zakres PASS obejmuje jeden jawnie dopuszczony starszy obraz klienta, jedną sesję CMD oraz wymianę klienta przy nieprzerwanym działaniu tego samego właściciela IT-0011D. Próby z wcześniejszym właścicielem i długą nieobecnością należą do osobnych scenariuszy.
