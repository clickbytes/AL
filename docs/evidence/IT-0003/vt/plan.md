# IT-0003 · AL/01 · próba XTerm.NET

2026-12-18 · Przed implementacją. Hipoteza: XTerm.NET 3.0.3 pozwoli bez UI odtworzyć ten sam stan terminala na opublikowanych EXE managed oraz Native AOT win-x64 (.NET 10), bez tłumienia diagnostyki IL. Sprawdzić metadane, licencję i źródło NuGet przed użyciem biblioteki.

1. Dla tekstu `Ażółć` podać UTF-8 jednorazowo i po jednym bajcie. Porównać tekst z wejściem oraz położenie kursora. Udokumentować, kto odpowiada za dekodowanie.
2. SGR 31, litera R, SGR 0, litera N. Odczytać zawartość obu komórek i potwierdzić czerwony indeks pierwszej oraz domyślny kolor drugiej.
3. Na ekranie głównym napisać MAIN, włączyć DECSET 1049, ustawić kursor w lewym górnym rogu i zapisać ALT. Potwierdzić aktywność alternatywnego bufora i jego tekst, następnie po DECRST 1049 sprawdzić MAIN.
4. Powiększyć siatkę z 20×5 do 30×8. Sprawdzić wymiary, zachowanie znaku i zapis w prawym dolnym rogu.
5. Jeśli próbka ConPTY będzie dostępna, porównać stan po odtworzeniu całego strumienia i w porcjach. Zapisać skrót wejścia oraz ograniczenia dowodu.

Zapisać wyniki każdego przypadku, diagnostykę obu publikacji i ograniczenia. Rozbieżność zachować przed zmianą jednego czynnika. Stan logiczny komórek nie dowodzi jakości renderowania.

**Doprecyzowanie 12:55 UTC po otrzymaniu prób 01 i 02, przed odtworzeniem.** Porównać wynik po podaniu całych odcinków przed i po resize z podaniem po jednym bajcie. Dodatkowo odczytać widoczność każdego znacznika z kroku observed na granicy OutputBytes i porównać skróty podziału według kroków z porcjami jednobajtowymi. To sprawdza także stan przed wyczyszczeniem końcowego ekranu TUI. Dane oraz wartości znaczników były znane przy projektowaniu tego sprawdzenia.
