# IT-0008 · Devolutions Core · pochodzenie pustej kolumny

2026-12-18 · Przed pomiarem. Hipoteza: na ekranie 12×5 po podaniu UTF-8 jednej z dwóch sekwencji `abcde界fg` i `abcde 界fg` (druga ma U+0020 na pozycji 5), zwężeniu do 6 i poszerzeniu do 12 kolumn obserwowalne końcowe komórki i kursor są takie same. Jeżeli różnią się jawne właściwości, sprawdzić, czy identyfikują pochodzenie pustego miejsca. Brak różnicy uzasadnia wniosek tylko dla badanego zakresu publicznego API.

W obu przypadkach nowy TerminalEngine z Devolutions.Terminal.Control 2027.1.0, domyślne tryby, jedna porcja bajtów bez BOM i końca wiersza. Zapisać dane po zapisie, zwężeniu i poszerzeniu. Porównać wymiary, kursor, właściwości bufora i wiersza udostępnione przez API, widoczny tekst i wartości wszystkich publicznych pól oraz właściwości komórek wraz z atrybutami. Sprawdzić również dane migawki dostępne bez odwołań do prywatnych składowych.

Nie usuwać spacji. Warunkiem wykorzystania rozróżnienia w produkcie byłby trwały, udokumentowany sygnał pochodzenia. Jedna różnica przypadkowej wartości nie wystarcza. Próbę ograniczyć do publicznego API managed .NET 10 win-x64 bez GUI, bo w [porównaniu](../vt/results.md) stany managed i AOT były zgodne.
