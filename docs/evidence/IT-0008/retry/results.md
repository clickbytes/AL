# Po odmowie 8 MiB mniejsze żądanie nadal działa

2026-12-18 · [Plan](plan.md) · [Dane](attempt-01/) · [Kod potomka](../../../../spikes/AL.CommitProbe/CommitRetry.cs) · [Weryfikacja](../../../../spikes/AL.CommitProbe/verify.py)

Po 44 udanych blokach potomka kolejne 8 MiB zostało odrzucone z błędem 1455. Przed zwolnieniem któregokolwiek wcześniejszego bloku wykonano dokładnie jedną dodatkową próbę. We wszystkich sześciu przebiegach suma PrivateUsage po pierwotnej odmowie była o 4 939 776–5 746 688 B mniejsza od limitu. Suma jest obserwacją pomocniczą. Wstępny odczyt wykonano w nadzorcy, odczyty wokół kolejnej alokacji wewnątrz potomka.

| Ponowne żądanie | Wynik | Zmiana PrivateUsage potomka | Po zwolnieniu nowego bloku |
|---|---|---:|---:|
| 2 MiB | 3/3 sukcesy, zapis na każdej stronie | +2 101 248 B | −2 101 248 B |
| 8 MiB | 3/3 odmowy 1455 | 0 B | brak bloku, zmiana 0 B |

We wszystkich próbach procesy pozostały pod kontrolą, zakończyły się z kodem 79 i pozostawiły pustą grupę. **Hipoteza o dostępności mniejszej alokacji potwierdzona. GOV-03 nadal FAIL** według pierwotnego progu. Zarejestrowany szczyt większy niż limit współistnieje z udaną mniejszą alokacją. Szczyt nie reprezentuje bieżącego wykorzystania. Obserwacja nie wyklucza krótkich przekroczeń ani nie rozstrzyga wewnętrznego mechanizmu Windows.

W następnej próbie sprawdzić, ile z nadwyżki wiąże się z rezerwacją zakresu adresów. Wstępnie zarezerwować zakres bez przyznania commit i porównać osobne wywołania MEM_COMMIT z użytym tu MEM_RESERVE | MEM_COMMIT. Nadal zachować licznik szczytu i osobno ustalić udokumentowaną metrykę potwierdzającą egzekwowanie. Bez przeliczania historycznych wyników na PASS.

### Odtworzenie

Bez obciążenia `rtk proxy python -B spikes/AL.CommitProbe/verify.py docs/evidence/IT-0008/retry/attempt-01`. Nowe pomiary w pustym katalogu, PowerShell 7 na hoście próby. Program wiąże istniejące pliki AL.PtyProbe oprócz punktu wejścia.

~~~powershell
$art = "$env:TEMP/AL-commit-$([guid]::NewGuid())"
rtk proxy dotnet publish spikes/AL.CommitProbe -c Release --no-self-contained --artifacts-path $art
if ($LASTEXITCODE) { throw 'publish' }
rtk proxy python -B spikes/AL.CommitProbe/verify.py "$art/data" --run "$art/publish/AL.CommitProbe/release_win-x64/AL.CommitProbe.exe"
~~~

Proces badany zwraca 1 przy niezaliczeniu bramki. Skrypt zwraca 0 przy potwierdzonym wyniku diagnostyki z oczekiwanym FAIL i przerywa serię przy innej awarii.
