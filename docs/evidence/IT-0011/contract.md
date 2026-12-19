# IT-0011 · K6 · sesja v1

18 grudnia 2026 UTC. Koordynator po [G1](../IT-0010B/gate.md). Projekt przed próbą integracji. Lokalny Windows x64, jedno logowanie. AL.SessionHost jest osobnym właścicielem R02. Sondy diagnostyczne R01 nie przyjmują wejścia terminala.

## Tożsamość i transport

- Przestrzeń instalacji wynika z katalogu, SID i numeru sesji Windows. Opcjonalny GUID AL_SESSION_INSTANCE izoluje testy. Jeden właściciel pod mutexem tworzy nową losową Generation po każdym uruchomieniu. GUID sesji żyje tylko w tej generacji. PID i czas startu UTC w tickach opisują powłokę.
- Kontrola i odczyt używają osobnych trwałych nazwanych potoków CurrentUserOnly. Obie strony weryfikują przez system operacyjny żywy proces, sesję, ścieżkę sąsiedniego programu i SHA-256 z session.images. Zakładamy zaufaną publikację i chroniony katalog. Zmiana samego zestawu plików przez właściciela konta wykracza poza ten model. Sonda tylko w paczce testowej.
- Powitanie na kanale sterowania nadaje Client i Generation. Drugi kanał potwierdza oba oraz ten sam PID i czas startu. Ramka ma długość little-endian i payload JSON UTF-8. Wersja, ID żądania, Client i Generation wiążą odpowiedź. Po utracie odpowiedzi wynik operacji może być nieznany. Klient nie powtarza zapisu automatycznie.
- List i Attach odczytują stan. Create przyjmuje wyłącznie cmd albo powershell i rozmiar. Read wymaga dołączenia. Offset −1 zamawia pełny stan, równy bieżącemu daje pusty Frame. Stan opisuje siatkę, kursor, historię, tryby i offset. Gap sygnalizuje wyjście poza zachowany zakres. Sprawdzić ciągłość krótkiej przerwy osobno, sam końcowy ekran nie dowodzi odtworzenia zmian.

## Przejścia

1. A otwiera kontrolę i dane, tworzy S, uzyskuje Epoch 1 i CanWrite. B dołącza jako obserwator, może czytać.
2. B wykonuje Take(S,1). Właściciel serializuje zmianę pod blokadą S, zwraca wersję 2. Druga próba z 1 przegrywa. Tylko aktualny kontroler z aktualną wersją może pisać, zmieniać rozmiar i zakończyć sesję. Sprawdzenie i efekt są w tej samej sekcji. Odrzucony zapis nie trafia do PTY.
3. Detach usuwa uczestnictwo. Zamknięcie okna albo EOF usuwa połączenie z sesji i zwalnia jego prawo z podniesieniem wersji. Brak okien nie zatrzymuje odczytu VT ani żywej powłoki. C po List i Attach przejmuje wolne wejście przez Take z odczytaną wersją.
4. Close przez kontrolera kończy grupę procesów. Po wyjściu ostatniej powłoki i odłączeniu klientów host może wygasnąć. Śmierć hosta kończy zadania chronione Job Object. Nowa generacja startuje pusta. Brak odtwarzania procesów po restarcie Windows.

## Próby odbioru

W izolowanych instancjach wykonać parę powłok, konflikt przejęcia, odrzucenie starego zapisu i resize, powrót po zamknięciu i awarii okna po >3 s, zgodną zmianę klienta, utratę właściciela i pełne sprzątanie. Porównać znacznik, licznik, ekran i prawa. Zachować tylko syntetyczne metryki. Recenzja osobna po integracji. [Harmonogram](../../plans/IT-0010B-IT-0011.md).
