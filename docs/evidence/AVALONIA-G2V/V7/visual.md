# V7.A · geometria

[Porównanie](compare.html) · [Pliki i sumy](pairs.json) · [Wynik](results.md)

Próbki Carbon w skali obrazu 1∶1. Współrzędne liczone od zera. Zmierzono ciągłe odcinki jednolitego koloru w środkowej kolumnie i środkowym wierszu PNG. Są to granice widocznego tła. Nie wyznaczają rozmiaru obszaru interakcji.

| Widok | Makieta | Avalonia | Wniosek |
|---|---|---|---|
| PowerShell 1920 × 1050 | tło od y=52, stopka od 1026 | 52 i 1026 | Zachować pionową geometrię. |
| Sidebar i Resources | terminal lub treść od x=216 | x=216 | Zachować szerokość. |
| Inspektor | koniec tła terminala przy x=1688 | x=1688 | Prawa kolumna z obramowaniem zajmuje 232 px. |
| Paleta | jednolite tło y=79–430 | y=79–430 | Osobno ocenić cień i zawartość listy. |
| Commands | ostatni piksel ciągłego tła terminala y=788 | y=786 | Różnica 2 px. Zachować jawne zatwierdzenie. |
| Split i Find po prawej, 1040 × 680 | granica x=520, 1 px | przerwa między tłami x=518–523, dodatkowa krawędź przy 1039 | Sprawdzić cienką kreskę z szerszym przezroczystym obszarem przeciągania. |

Pierwszy start, Find, Settings i Layouts wymagają oceny treści i typografii przy rzeczywistych danych. Nie przeprowadzono pełnego audytu kontrastu, ikon ani obcinania wszystkich tłumaczeń. Pary leżą obok raportu, aby podgląd działał bez serwera.
