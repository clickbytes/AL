# IT-0008/AL — dwie wartości JobMemoryLimit

**W każdej z trzech par obniżenie limitu o 64 MiB zmniejszyło liczbę przyjętych bloków o osiem. GOV-03 pozostaje FAIL.** Wynik odpowiada [prerejestracji](plan.md) 8 ± 1. We wszystkich sześciu przebiegach Windows odmówił kolejnej alokacji z kodem 1455, a PeakJobMemoryUsed przekroczył skonfigurowany limit. [Podsumowanie liczbowe](summary.json) i [kody wyjścia](pairs/exit.txt) zachowują ujemne oceny.

## Obserwacje

Wariant A miał limit 384 MiB (402 653 184 B), B miał 320 MiB (335 544 320 B). W obu wariantach próbowano przydzielać i zapisywać bloki 8 MiB. Kolumna PrivateUsage pokazuje sumę PowerShell i potomka. W każdym przebiegu wartość po ostatnim sukcesie była identyczna z wartością po odmowie przed zwolnieniem bloków. Stąd jedna wartość i jedna odległość od limitu dla obu chwil.

| Para | Przebieg | Sukcesy | PrivateUsage (B) | Poniżej limitu (B) | Szczyt po odmowie (B) | Ponad limit (B) |
|---|---|---:|---:|---:|---:|---:|
| 1 | [01 A](pairs/01-A.json) | 44 | 395 264 000 | 7 389 184 | 403 668 992 | 1 015 808 |
| 1 | [02 B](pairs/02-B.json) | 36 | 327 884 800 | 7 659 520 | 336 289 792 | 745 472 |
| 2 | [03 B](pairs/03-B.json) | 36 | 328 609 792 | 6 934 528 | 337 014 784 | 1 470 464 |
| 2 | [04 A](pairs/04-A.json) | 44 | 395 558 912 | 7 094 272 | 403 963 904 | 1 310 720 |
| 3 | [05 A](pairs/05-A.json) | 44 | 395 149 312 | 7 503 872 | 403 554 304 | 901 120 |
| 3 | [06 B](pairs/06-B.json) | 36 | 328 052 736 | 7 491 584 | 336 457 728 | 913 408 |

Wariant A przyjął 352 MiB testowych alokacji, B przyjął 288 MiB. Pozostałe zobowiązania obejmują działanie procesów. W każdym przypadku przed odmową pozostało mniej niż 8 MiB do limitu. Szczyt przy odmowie wzrósł o **8 404 992 B** w każdym przebiegu, a suma PrivateUsage zmieniła się o **0 B**. Te dane są spójne z [obserwacjami IT-0005](../../IT-0005/al/results.md). Zmiana progu odmowy wraz z ustawieniem JobMemoryLimit przemawia za rzeczywistym wpływem limitu. Same odczyty punktowe nie wyjaśniają mechanizmu księgowania przez Windows, nie wykluczają przejściowego przekroczenia i nie pozwalają zastąpić szczytu sumą PrivateUsage. Następna niezależna zmienna do zbadania to wielkość odrzuconego żądania przy stałej wartości limitu.

## Kontrole i ograniczenia

W każdej próbie przed wznowieniem i po pracy potwierdzono limit pamięci oraz 5% CPU, kill-on-close i maksymalnie dwa procesy. PowerShell należał do własnej grupy przed wznowieniem, a zwykły potomek przed testowymi alokacjami. Sprawdzono czasy utworzenia na utrzymywanych uchwytach, tożsamość zgłoszoną w strumieniu, liczbę aktywnych procesów 2 oraz zgodność po pracy. TerminateJobObject zakończyło oba procesy kodem 79. W każdym job pozostało 0 aktywnych procesów. Kod 1 programu pomiarowego we wszystkich próbach odzwierciedla niespełnione kryterium szczytu. Skrypt serii sprawdza poprawność przebiegu i sprzątanie niezależnie od oceny bramki.

Jeden host Windows 10.0.19044 x64, 16 procesorów logicznych, SDK 10.0.403, .NET 10.0.14 i PowerShell 7.6.6. Przed przydziałem PowerShell był już członkiem innego job. Polityki nadrzędnej nie zmieniano. Każdy pomiar rozpoczynał się przy ponad 112 mld bajtów dostępnej pamięci fizycznej. Próby wykonano sekwencyjnie bez wymuszonej presji systemowej. Podane wyniki dotyczą tego hosta i jednego rodzaju syntetycznych alokacji.

## Odtworzenie

[Skrypt](measure.ps1) kopiuje 24 pliki źródłowe i projektowe do dwóch osobnych drzew w TEMP. [Skróty A](pairs/A.sha256) zgadzają się z [IT-0007](../../IT-0007/al/sources.sha256) po usunięciu prefiksu ścieżek. [Skróty B](pairs/B.sha256) różnią się tylko dla ResourceTrial.cs. [Pełna różnica](pairs/variant.diff) pokazuje zastąpienie stałej 384 przez 320 wyłącznie w tymczasowej kopii. Oba warianty opublikowano jako managed z oddzielnymi katalogami artefaktów. Każdy JSON ma pole probeSha256 zweryfikowane podczas pomiaru względem opublikowanej DLL.

Z katalogu repozytorium wskazać nieistniejący katalog wyjściowy. Uruchomienie samego check.ps1 bez parametrów przelicza archiwalne odczyty bez uruchamiania obciążenia.

```powershell
rtk proxy pwsh -NoLogo -NoProfile -File docs/evidence/IT-0008/memory/measure.ps1 -Destination "$env:TEMP/AL-memory-review"
rtk proxy pwsh -NoLogo -NoProfile -File docs/evidence/IT-0008/memory/check.ps1 -Folder "$env:TEMP/AL-memory-review"
rtk proxy pwsh -NoLogo -NoProfile -File docs/evidence/IT-0008/memory/check-identities.ps1
```

## Dodatkowa obserwacja PID

[Audyt wcześniejszych i nowych prób](check-identities.ps1) rozbudował historyczny zbiór IT-0007 o dwanaście par PID i czasu utworzenia. [W 27 plikach znalazły się 62 pary i 61 różnych PID](identities.json). Windows naturalnie ponownie przydzielił PID 4056. [W IT-0004](../../IT-0004/al/containment-01.json) zawieszony proces miał FILETIME 134420725224355726 i zakończył się kodem 80. W [próbie 05 A](pairs/05-A.json) PowerShell otrzymał ten sam PID, FILETIME 134420735209784775 i zakończył się kodem 79.

To obserwacja po zakończeniu procesów. [IT-0007](../../IT-0007/al/results.md) sprawdziło odrzucenie celowo zmienionego czasu na żywym uchwycie. W trakcie rzeczywistego ponownego użycia PID nie wykonano operacji ze starą referencją. Żadna próba nie wymuszała rotacji PID.
