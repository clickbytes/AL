# IT-0005 · SG04 — kontekst i wznowienie

**Pakiet B gotowy, 2026-12-18.** [Plan](../plan.md) rozdziela odpowiedź na podstawie specyfikacji i wznowienie na podstawie raportów. Do pierwszej próby należy przekazać wyłącznie [context-b.txt](context-b.txt) i ustalone wcześniej polecenie. Nie przekazywać tego raportu, grafu, wyników ani historii. Wynik świeżej sesji podlega oddzielnej ocenie.

## Pakiet źródłowy

[Generator](../../../../tools/SoftwareGraph/SourceContext.cs) używa zwalidowanych odwołań SG00 do oryginalnego tekstu START.MD. Do sześciu punktów §13/R00, bramki, siedmiu kryteriów §14.2 i przypięcia §2.2 dodaje z samego dokumentu pierwsze akapity §8.3 i §14.3 oraz dwa akapity §16.4. Pakiet pomija pozostałe fragmenty, ręczne adnotacje scenariuszy i stan prac po napisaniu specyfikacji. W teście zmiana pól `expect` w kopii SG00 nie zmieniła pakietu.

- Rozmiar **5535 bajtów UTF-8** razem z nagłówkami, opisem braków, zakresami, końcowymi spacjami źródłowymi i LF. SHA-256 `c3f58251a829d596026f86597b19d5c82999aea5e58819a3fe67166b4bfd599c`.
- Limit 6000 bajtów wybrano jako konserwatywną górną granicę liczby tokenów dla BPE scalającego bajty bez normalizacji, wyłącznie dla zawartości pakietu. Faktycznej tokenizacji modelu, kosztu rozmowy i treści polecenia tu nie mierzono.
- [Testy](../../../../tools/SoftwareGraph/verify.py) dały 16/16, w tym 14 wcześniejszych. Potwierdzono wszystkie 19 wycinków bajt po bajcie i nagłówki. Przy 5535 B uzyskano identyczny wynik. Przy 5534 B i 512 B CLI podało wymagany rozmiar, kod 1 i pusty stdout. Nie zwraca urwanego kryterium.

## Wznowienie na wejściu do IT-0005

[Osobny widok planu](resume-plan.json) opiera się na dwóch jawnych deklaracjach. Za wystarczające do kolejnego eksperymentu uznano odtworzenie bazy w [IT-0001](../../IT-0001/al/environment.md) i zakres PTY-01 wraz z porównaniem VT w [IT-0003](../../IT-0003/results.md). To decyzja planistyczna, pełna ocena VT pozostaje otwarta.

1. Pierwsze według numeracji jest R00-aot. [AOT-01 jest częściowe](../../IT-0002/results.md) do czasu powtórzenia na czystym Windows. Transport czeka na AOT, ADR na transport i próbę sesji.
2. Równolegle dostępne jest R00-session. [Raport IT-0004](../../IT-0004/al/containment.md) i [zarejestrowane próby](../../IT-0004/sg/runs.json) potwierdzają dodatnią kontrolę i odmowę przypisania. Brak próby ponownego użycia PID. Zachować regresje PTY-01 i GOV-02.
3. Dla tej iteracji [plan AL](../plan.md) wybiera R00-session. W żywej sesji ConPTY sprawdzić utratę klienta, ciągłość właściciela, generacji i postępu potomka oraz wejście po ponownym podłączeniu (SESS-01). Rejestrować CPU i commit drzewa (GOV-01 i GOV-03). Osobno sprawdzić kontrolowaną odmowę alokacji. Potwierdzić sprzątanie dopiero po jawnym zamknięciu.

To odtworzenie stanu przez autora na podstawie zapisanych raportów. Nie stanowi niezależnej próby wznowienia w nowej sesji.

## Odtworzenie z katalogu AL

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-SG01-check"
$cli = "$env:TEMP/AL-SG01-check/bin/SoftwareGraph/release/SoftwareGraph.dll"
$graph = "docs/evidence/IT-0001/sg/reference.json"
rtk proxy python tools/SoftwareGraph/verify.py $cli
rtk proxy dotnet $cli context START.MD $graph 6000
rtk proxy dotnet $cli context START.MD $graph 512
rtk proxy dotnet $cli plan START.MD $graph --done AL/task/R00-baseline AL/task/R00-conpty
~~~
