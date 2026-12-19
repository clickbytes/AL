# IT-0012 · lokalny ALC na Windows x64

19 grudnia 2026 · R1–R6 zaliczone w zakresie lokalnych operacji ALC. [Kontrakt](../../plans/IT-0012-R1.md) · [Schemat rejestru](../../plans/IT-0012-capabilities.json).

| Próba | Wynik |
|---|---|
| R2 · konsument deklaracji | PASS. Po usunięciu deklaracji fontu na kopii parser odrzuca odczyt i zapis. Schemat ma pięć pozycji. [Próba](registry-removal.md) |
| R3 · Commands | PASS. Osobne pole, cel, podpowiedzi i osobne przyciski Preview oraz Execute. Skróty Commands i palety konfigurowalne w bieżącym oknie. Test Headless objął konflikty, zmianę i wyłączenie. |
| R4 · parser i wykonanie | PASS. Pojedyncza instrukcja, zgodność typu i wartości, limit 256 znaków UTF-16, odmowa przy błędnej składni i nieznanym ID. Test portu obejmuje odmowę, utratę celu, anulowanie, błąd zapisu i efektywny odczyt. |
| R5–R6 · ALC-01 i lokalny REG-01 | PASS na Native AOT. Podgląd nie zmienia fontu. Zapis 16 DIP jest widoczny w siatce i odczycie. Zmiana przez paletę na 18 DIP pojawia się w odczycie. Kolejna karta zachowuje wartość domyślną. ALC widzi efekt Apply i Cancel dla motywu. Niepoprawny tekst pozostaje poza PTY. |
| R5 · operacje kart i podział | Działania okna używają tych samych identyfikatorów i handlerów. End session wymaga potwierdzenia. Zweryfikowany split pokazuje drugą kopię obrazu sesji, tylko do odczytu. |
| Regresja okna | PASS. Niezależny instrumentowany AOT potwierdził Unicode, resize 112 × 30 → 92 × 25, odzyskanie migawki po luce, Ctrl+C i sprzątanie. |

Paczka `artifacts/IT-0012/app`, [manifest 18 plików](app.json). Narzędzie `tools/r02/publish.py` kopiuje także projekt AL.Commands. [Piksele](self.json) · [PowerShell i CMD](live.json) · [render okna po próbie](workspace.png).

~~~powershell
rtk proxy dotnet run --project tests/Unit/AL.Commands.Parser.Tests -c Release
rtk proxy dotnet run --project tests/Unit/AL.Commands.Registry.Tests -c Release
rtk proxy python -B tests/Integration/WindowRecovery/run.py artifacts/IT-0012/lab
~~~

`--preview` na paczce lab odtwarza próbę R6 na programowo generowanych zdarzeniach. Jednostki czasu i retencji czekają na właściwe deklaracje. Pełne REG-01 obejmuje późniejsze integracje. Konfiguracja skrótów i fontu jest w pamięci, a podział na niezależne sesje przechodzi do IT-0014. Następne próby po stronie AL obejmują S1–S3 z rzeczywistym TUI i pracę nad budżetami GOV1. SG06 i SG07 zachowują osobne kryteria. AL pozostaje bez indeksu CodeGraph.
