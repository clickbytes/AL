# IT-0004 · SG05, część 1 — zapis prób GOV-02

**PASS w zakresie rejestracji, 2026-12-18.** Zgodnie z [planem](../plan.md) [zapis dwóch przebiegów](runs.json) wiąże każdy wynik z SHA-256 źródła, wiersza GOV-02 i raportu, wersją narzędzia, komendy i środowiska. W każdej parze próba odmowna i kontrolna mają taki sam skrót komendy. Między przebiegami skrót zmienia się. W obu przypadkach użyto tej samej wersji narzędzia. Źródłem skrótów narzędzia i komendy jest raport AL.

| Raport | Odmowa | Kontrola dodatnia |
|---|---|---|
| [01](../al/containment-01.json) | PASS, 23 ms, błąd 5, wyjście 80 | PASS, 271 ms, wyjścia 79 i 79 |
| [02](../al/containment-02.json) | PASS, 20 ms, błąd 5, wyjście 80 | PASS, 223 ms, wyjścia 79 i 79 |

[Adapter AL](../../../../tools/SoftwareGraph/Adapters/ContainmentAdapter.cs) sprawdza pola obserwacji. Odmowa wymaga nieudanego przypisania bez wznowienia, bez znacznika i z zakończeniem procesu. Warunkiem zaliczenia jest także poprawna kontrola z tym samym poleceniem, w tym przypisanie przed wznowieniem, utworzenie znacznika, zgodność tożsamości potomka, potwierdzenie pracy i zakończenie drzewa. [Wspólny zapis](../../../../tools/SoftwareGraph/Evidence.cs) nie zna Windows ani reguł klasyfikacji odmowy.

## Odtworzenie

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-SG01-check"
$cli = "$env:TEMP/AL-SG01-check/bin/SoftwareGraph/release/SoftwareGraph.dll"
rtk proxy python tools/SoftwareGraph/verify.py $cli
rtk proxy python tools/SoftwareGraph/verify_containment.py $cli
rtk proxy dotnet $cli containment START.MD docs/evidence/IT-0004/al/containment-01.json
~~~

Build bez ostrzeżeń. Regresje 14/14 oraz [3/3 testy rejestracji](../../../../tools/SoftwareGraph/verify_containment.py). Bez raportu lub po usunięciu próby odmownej CLI sygnalizuje NOT RUN kodem 3. Zgodne rzeczywiste dane dały kod 0. Dziesięć zmian pojedynczych pól na kopiach, w tym nieoczekiwany sukces przypisania, dało FAIL i kod 1 pomimo niezmienionej etykiety PASS w raporcie. Testy odczytują bezpośrednio kody CLI.

Zapis ocenia spójność raportu względem wskazanej wersji specyfikacji. Nie potwierdza ponownego użycia PID i nie zmienia stanu całego kryterium ani R00. W kolejnym zakresie SG05 trzeba sprawdzić aktualność historycznego wyniku po zmianie wymagania.
