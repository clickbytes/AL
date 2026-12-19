# IT-0008 · VT · kryteria przed próbą

2026-12-18 · XTerm.NET 3.0.3 oraz Devolutions.Terminal.Core.dll z Devolutions.Terminal.Control 2027.1.0, bez GUI. Ponowić [pierwotne próby](../../IT-0003/vt-alternative/plan.md) z tych samych źródeł i nagrań w świeżych katalogach. Potem dla nowej serii uruchomić każdy wariant w oddzielnej instancji terminala. Domyślne tryby i historia biblioteki.

UTF-8 bez BOM, po jednym wywołaniu API dla całego wejścia i po jednym dla każdego bajtu. Pozycje (x,y) od zera. Każdy ekran ma 5 wierszy. Strzałka oznacza wyłącznie resize już zasilonego terminala, bez odtwarzania danych. W tabeli `\u0301` oznacza U+0301, `\r\n` oznacza CR LF, 界 to U+754C, 🐱 to U+1F431. Brak końcowego znaku nowego wiersza.

| ID | Sekwencja | Kolumny | Oczekiwane wiersze z treścią i kursor |
|---|---|---|---|
| wide | `A界B` | 12 | A界B (4,0) |
| combining | `Ae\u0301B` | 12 | Ae z akcentem na e, potem B (3,0) |
| astral | `a🐱Z` | 12 | a🐱Z (4,0) |
| ascii | `abcdefghi` | 12→6→12 | abcdefghi (9,0), abcdef / ghi (3,1), przywrócony pierwszy stan |
| mark | `abcde\u0301fghi` | 12→6→12 | Jak ascii z akcentem na e przez wszystkie etapy |
| edge | `abcde界fg` | 12→6→12 | abcde界fg (9,0), abcde / 界fg (4,1), przywrócony pierwszy stan |
| wrap | `abcde界fg` | 6→12 | abcde / 界fg (4,1), abcde界fg (9,0) |
| hard | `abc\r\ndef` | 12→6→12 | W każdym etapie oddzielne wiersze abc / def (3,1) |

Wymagać identycznych widocznych komórek, szerokości znaku, oznaczeń kontynuacji i kursora przy podawaniu porcji oraz całości. Porównać wyniki managed oraz AOT. Pierwsza komórka szerokiego znaku ma szerokość 2, po niej występuje pusta kontynuacja. Pozostałe znaki zajmują po jednej komórce. Akcent pozostaje na poprzedzającym e. Dopuścić równoważny zapis NFC, zachować rzeczywiste kody znaków. Inne pozycje mają być puste, bez osieroconych kontynuacji.

Hipoteza: oba silniki obsłużą fragmentację. Zwężanie z kursorem w przetwarzanym wierszu i pusta kolumna przed szerokim znakiem są ryzykiem. Oczekiwane przełamanie miękkich linii, zachowanie twardych granic, położenie kursora i szerokość emoji są polityką próby AL. Niezgodność z nią nie rozstrzyga o błędzie implementacji standardu VT. Przypadek zalicza wszystkie swoje etapy albo nie przechodzi. Nie zmieniać kryteriów po wyniku.
