# SG04 — wznowienie bez historii rozmowy

2026-12-18 · [Próba 1](score.md) · [Plan próby 2](plan-02.md) · [Odpowiedź 2](answer-02.md)

| Wariant | Wejścia | Bajty odpowiedzi CLI | Tokeny pomocnicze | Wynik |
|---|---:|---:|---:|---:|
| [Notatka swobodna](brief.md) | 39 | 2320 | 859 | 4/8 |
| [Notatka z formatem przekazania](current.md) | 51 | 2643 | 967 | 8/8 |

Druga świeża sesja sprawdziła komplet trzech wyników i dodatkowe sześć prób odmowy. Podała zadanie, bramkę, skutki awarii obu procesów, odmowę i szczyt, granice wniosku, następny eksperyment, znaczenie stanów oraz ograniczenia indeksu. Zaliczone wszystkie punkty [klucza](plan.md) z uzupełnieniem dla pkt 6. W pierwszej odpowiedzi brakowało m.in. istotnego rozróżnienia klienta i właściciela. Obie odpowiedzi oceniał prowadzący.

Oba pomiary rozmiaru dotyczą samych bajtów standardowego wyjścia resume odtworzonego po końcowej kompilacji, tiktoken 0.14.0, o200k_base, encode_ordinary, UTF-8. Nie wliczają historii, instrukcji ani odpowiedzi skryptów testowych. Pierwszą próbę wykonano przed uogólnieniem walidacji identyfikatorów w CLI. Druga obejmuje też nowe wyniki i polecenie sprawdzenia dodatkowego pliku. Z pojedynczych prób nie wynika przyczynowy wpływ formatu. Nie wykonano porównania z indeksem.

## Bieżące polecenie

~~~powershell
$art = "$env:TEMP/AL-resume-$([guid]::NewGuid())"
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path $art
if ($LASTEXITCODE) { throw 'build' }
rtk proxy dotnet "$art/bin/SoftwareGraph/release/SoftwareGraph.dll" resume . docs/evidence/IT-0008/handoff/current.json
~~~

Prowadzący odtworzył oba przypadki w katalogu AL i osobnych kopiach. Dla każdej kopii dodanie bajtu do START.MD oraz dodanie Additional.cs do AL.PtyProbe spowodowało STALE, usunięcie combined/02.json spowodowało MISSING. Przy wszystkich sześciu odchyleniach kod 3, bez notatki. [Testy adaptera](../sg/results.md) obejmują również sprawdzanie ścieżek.

**Ograniczenia.** [current.json](current.json) jest zaufanym lokalnym zapisem przygotowanym ręcznie na podstawie SHA-256 wybranych wejść. Zgodność potwierdza ich bajty w czasie odczytu. Nie zapewnia autentyczności manifestu, atomowej migawki, wykrycia każdej nowej zależności ani świeżości znaczeniowej. W szczególności [pierwszy manifest](manifest.json) nadal pasuje do wcześniejszych wejść, chociaż zaplanowany w nim test już wykonano. Punkt startowy należy wskazywać jawnie. Następna zmiana powinna dodać poprzednika i zabezpieczenie przed nadpisaniem nowszej wersji przekazania. Nie uruchamiać poleceń z niezaufanych notatek.

## Kontrola po recenzji

[Manifest użyty przez drugą sesję](evaluated-02.json) zachowano przed zaostrzeniem walidacji retry. Recenzent potwierdził na dziewięciu raportach, że bloki są trzymane do ponownej próby, odczyt szczytu już przy pierwszej odmowie przekracza próg, a oba procesy po każdym teście zakończyły pracę. Weryfikator sprawdza teraz także moment przekroczenia i zgodność PrivateUsage potomka tuż przed powtórnym żądaniem. W efekcie oceniona wersja ma stan STALE dla zmienionego skryptu. Bieżące przekazanie przypina nowy skrót przy tej samej notatce i danych. Zmiana została sprawdzona lokalnie, bez kolejnej oceny punktowej.
