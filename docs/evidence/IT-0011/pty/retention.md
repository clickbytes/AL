# PTY-02 · wynik retencji RC06

[Założenia](retention-plan.md) · [Dane](retention-01.log) · [Implementacja](../../../../tests/Unit/AL.Terminal.Tests/RetentionChecks.cs)

~~~powershell
rtk proxy dotnet run -c Release --project tests/Unit/AL.Terminal.Tests "-p:CorePath=$stage/Devolutions.Terminal.Core.dll" --artifacts-path $tests -- retention
~~~

- Dokładnie 65 536 bajtów od początku zachowuje dwa wpisy. Po dodaniu jednego bajtu offset 0 wymaga migawki, offset 1 daje ciągły odcinek. Zmiana tablicy w poprzednio wydanej odpowiedzi nie zmieniła danych przy ponownym odczycie.
- 256/256 zgodnych porównań. Dwa egzemplarze parsera, po 64 MiB plus znaczniki, na końcu offset 67 117 824 uwzględniający także resize. W każdym cyklu uzyskano stan po luce. Żadnej różnicy obrazu, kursora, trybów, kolorów, historii ani szerokości znaków między zasileniem całymi blokami i fragmentami o długości do 4096 bajtów. Jest to test na wspólnym silniku VT.
- Każdy wiersz sample zawiera numer cyklu, offset, pamięć prywatną w B, pamięć zarządzaną w B i liczbę uchwytów. Mediana prywatnej pamięci przedostatnich czterech próbek 32 884 736 B, ostatnich czterech 33 802 240 B. Różnica 0,875 MiB. Maksimum z próbek 34 586 624 B. Mediana uchwytów 217 w obu oknach. Próg 16 MiB nie został przekroczony. Nie estymujemy chwilowych szczytów między próbkami.

[Test powłok na publikacji](../integration/rc06-terminal-01.log) osobno sprawdził terminal interaktywny, Unicode, zmianę rozmiaru, oba rodzaje bufora, Ctrl+C i zamknięcie. Krótki przyrost 508 → 830 zawierał 37 wpisów oraz 6 zmian rozmiaru. W buforze alternatywnym 888 → 263 089 oraz głównym 263 147 → 525 345 zastosowano migawkę po luce. Dalsze wejście przesunęło offset do 525 402.
