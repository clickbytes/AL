# Odtworzenie IT-0008B/AL

Z katalogu repozytorium. Do odczytu istniejących wyników wystarczy Python 3.10+ i polecenie poniżej. [Weryfikator](../../../../spikes/AL.ReserveProbe/verify.py) odczytuje sześć zapisów i sprawdza ich kolejność, przypisanie do binariów, stan grupy, tożsamość i sprzątanie. Porównuje też obserwacje z surowym strumieniem. Zwrócony JSON zawiera osobną ocenę hipotezy i liczbę przekroczeń progu. Kod wyjścia weryfikatora oznacza możliwość przeliczenia kompletnej serii.

```powershell
rtk proxy python -B spikes/AL.ReserveProbe/verify.py docs/evidence/IT-0008B/memory/reserve-01
```

Nowe pomiary wymagają hosta Windows x64, 16 procesorów logicznych, strony 4096 B, PowerShell 7, .NET 10 i wolnego okna bez innych planowanych obciążeń. Użyć nowego katalogu. Zmiana wspólnych źródeł względem listy bazowej zatrzymuje skrypt przed obciążeniem. Nie zastępować historycznych skrótów. Przy zmianie wersji przygotować oddzielną serię z własnym opisem wejść.

```powershell
$art = "$env:TEMP/AL-reserve-$([guid]::NewGuid())"
rtk proxy dotnet publish spikes/AL.ReserveProbe -c Release --no-self-contained --artifacts-path $art
if ($LASTEXITCODE) { throw 'publish' }
$exe = "$art/publish/AL.ReserveProbe/release_win-x64/AL.ReserveProbe.exe"
rtk proxy python -B spikes/AL.ReserveProbe/run.py $exe "$art/data"
if ($LASTEXITCODE) { throw 'Inspect incomplete series before another trial' }
rtk proxy python -B spikes/AL.ReserveProbe/verify.py "$art/data"
```

[Skrypt serii](../../../../spikes/AL.ReserveProbe/run.py) zapisuje przed pierwszym obciążeniem skróty opublikowanego EXE, DLL, PowerShell, planu, listy wejść oraz źródeł. Program pomiarowy zwraca 1, gdy nie spełnia pierwotnego progu pamięci. Skrypt niezależnie sprawdza zachowanie kontrolowanych procesów, stan stron i kompletność danych przed następnym przebiegiem. Jeśli program lub infrastruktura zawiodą, nie nadpisywać wyników nieudanej próby. Przed kolejnym uruchomieniem rozpoznać błąd i potwierdzić sprzątanie.
