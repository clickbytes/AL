# S2 · rejestr iteracji 19.12.2026

Czas UTC · [S1](../S1/results.md) · [Graf](../../../plans/AVALONIA-SESSIONS-S0-S4.md)

## 14:30–14:40 · G1 zamknięte, S2.A, S2.L i S3.B

- S1 zakończono na 8ee2bf0b. Po poprawce zamykania i inicjalizacji Vima zaliczono D1–D4, pełne R, WindowRecovery, dodatkową próbę Vima i odmowę w drugim oknie. SoftwareGraph po G1 miał stan CURRENT.
- Luna przygotowała ScreenLayoutView i ScreenLayoutState. L stwierdził niespójność ukrytego aktywnego ekranu z zapisywanym drzewem. Uzgodniono zachowanie podziału pomiędzy widocznymi ekranami oraz wybór pojedynczego ekranu po zmianie na ukrytą kartę. W trakcie zmiany pierwszy test mapowania miał stare dane. Ponowny zestaw D1b przeszedł.
- Sol przygotował plan przyłączania oraz niezależną próbę katalogu. Grupowanie jest oparte na parze generacja i ID terminala. Obserwacje pozostają osobne. S3.B nie daje samodzielnie wznowienia użytkownika.
- L połączył ekran katalogu Sessions, historię Layouts, tworzenie sesji i komendy podziału z Avalonia. Próba P3 buduje układ przez paletę. Pierwsza paczka S2 w trakcie odbioru. Przegląd wskazał zagnieżdżenie GridSplitter w dodatkowej siatce. Sprawdzić rzeczywistą zmianę szerokości i przeniesienie fokusu.

## 14:50 UTC · ok. 40 minut

- Pierwsze R dla S2 dało 6/8. Paleta i lista zapisów były odczytywane za wcześnie. Po zmianie warunków gotowości s2check1–3 przeszły odrębne ścieżki ekranu, katalogu i wznowienia. Próba s2check3 objęła przeniesienie ekranu i powrót do okna oraz odtworzenie P3 i pięć przerwanych paneli P4.
- Podział można korygować klawiaturą. Przesunięcie wewnętrznego separatora zachowało zewnętrzne 60/40. Próba nie potwierdza fizycznego przeciągania.
- Przy przeglądzie zamykania wykryto wyłączenie timera przed zapisem. L dodał zapis oczekującej zmiany przy zamykaniu i rozdzielił przygotowanie wszystkich okien od przyłączania obserwatorów. Sol rozszerzył P4 o jawny start jednego profilu, Luna sprawdza przenoszenie ekranów. Następny pomiar obejmuje szybkie zamknięcie, Resume po historii oraz start P4.

## 15:00 UTC · ok. 50 minut

- Paczka 3d1c5c10 przeszła D1–D4, JS, Python, Windows 8/8, WindowRecovery i sprawdzenie wejść. Raporty umieszczono w S2. Luna nie wykryła błędu w przejściu tam i z powrotem. Nie było próby dwóch niezależnych, już otwartych okien podczas równoczesnych ruchów.
- Następne próby korzystają z nowych binariów. s3check1 potwierdził New session z nazwą, jeden PID, anulowanie, zapis oraz odłączenie ostatniego ekranu. Menu powiększyło ekran, paleta przywróciła układ.
- s3check2 domknął P3 w jednym przebiegu. Po ruchu ekranu zapisano rzeczywisty układ, zamknięto okno, wznowiono z katalogu i sprawdzono 5 obserwatorów, 4 procesy, tożsamość każdego panelu, kolejność i proporcje. Dodano raport wiązań.
- W toku s3check3. Hipoteza do sprawdzenia to utrata hosta pomiędzy zaplanowaniem obserwacji i dołączeniem. Ścieżka Resume zachowuje pozycję niedostępnego panelu, polecenie Retry connection wymaga generacji i ID. Ruch i kopia mają utrzymać wycofywanie całej operacji przy błędzie.

## 15:10 UTC · zamknięcie godziny

- Sol wskazał rozróżnienie generacji kontrolera i panelu oraz fokus klawiatury po ponowieniu. Wprowadzono poprawki, s3check4 przeszedł. W pierwszym pełnym przebiegu S3 pozostał błąd testu Preview po wprowadzeniu pytania o zapis. Po dodaniu obsługi potwierdzenia świeża paczka 4ea75a13 uzyskała 8/8. Mapa wiązań potwierdza pięć paneli i cztery różne procesy. Na jednym widoku po wznowieniu obraz nadal pokazuje tekst powitalny.
- Po zakończeniu godziny domknięto już zleconą weryfikację i raport. Stan WindowRecovery i zakres dalszych powtórek są w [wynikach S3](../S3/results.md).
