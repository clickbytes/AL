# IT-0011C i IT-0011D · odbiór funkcjonalny

19 grudnia 2026. Windows x64, Native AOT. Paczka `artifacts/IT-0011D-check/app`, [manifest 18 plików](app.json).

| Próba | Wynik |
|---|---|
| B4 · układ | PASS dla widoku Avalonia przy 740 × 440 DIP, skale 100%, 150% i 200%. Natywne przejście między monitorami ma status NOT RUN. [Dowód](../IT-0011B/dpi.md) |
| C1–C3 · routing i widoki | PASS w próbie AOT z trzema kartami i dwoma oknami. Przejęcie pisania zmienia epokę, klient widzi odpowiedź od właściwej sesji. Odłączenie nieaktywnej karty zachowuje PID. Potwierdzone zakończenie aktywnej karty przywraca pozostałą kartę. |
| C4 · stary cel A → B → A | PASS na granicy kontrolera. Powrót zachował sesję i epokę, a zmienił aktywację. Stary cel nie zapisał do PTY i nie zmienił rozmiaru. Próba nie wstrzymywała odczytu rzeczywistego schowka ani nie przerywała procesu okna. [Wcześniejsza próba dwóch klientów](../IT-0011C/two-windows-baseline.md) |
| D2 · profil | PASS. Wybrano CMD w palecie. Istniejąca sesja zachowała tożsamość. Nowa karta użyła CMD. Niezależny test selektora symulował zniknięcie powłoki i powrót do Automatic. Preferencja obowiązuje w oknie. |
| D3 · błędy startu | PASS w testach hosta. Niedozwolone ID, niedostępna aplikacja, błąd startu Win32 i niepoprawne wymiary nie wykonały skutku i nie zajęły miejsca na sesję. |
| D3 · poprzedni klient | PASS w izolowanym lab z obrazami B i D. Ten sam host i PID CMD, licznik 3 → 24. [Próba zgodności](compat.md) |
| L · Linux x64 | PASS w kontenerze dla POSIX PTY z dwiema powłokami. Próba produktu Linux nadal w IT-0021. [Dowód](linux.md) |

Próby paczki D-check: [syntetyczne piksele](self.json), [PowerShell i CMD](live.json), [zrzut po pełnej ścieżce](workspace.png). `--preview` w lab uruchamia kontrolki przez programowe zdarzenia. W pierwszej próbie rozszerzenia test próbował pisać do ponownie dołączonej sesji bez przejęcia prawa po odłączeniu. Poprawiona próba przejmuje prawo i kończy się kodem 0.

Odbiór pokrywa kontrolowane okna Windows i modele Avalonia. Natywne mieszane DPI, faktycznie opóźniony schowek i awaria okna w scenariuszu trzech kart pozostają otwarte. Wcześniejsze wyniki awarii RC06 nie obejmują tego układu. Następna praca nad ALC zaczyna się od [kontraktu R1](../../plans/IT-0012-R1.md).
