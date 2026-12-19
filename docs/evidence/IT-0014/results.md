# IT-0014 · cztery panele na Windows

19 grudnia 2026. W1–W4 w przebiegu funkcjonalnym Windows x64. W palecie **Open pane workspace** otwiera okno dla bieżącej sesji. Panele mogą obserwować ten sam proces lub niezależne sesje. Wybór sesji, Split right, Split down, New shell + split, zmiana proporcji, Swap next, Move left i Detach pane zachowują tożsamość panelu. Nowy panel rozpoczyna jako obserwator i pokazuje PID. Prawo pisania jest jawne. Zamknięcie panelu odłącza klienta.

- Model układu przeszedł testy split, rozmiaru, zamiany, przeniesienia, aktywacji i zwijania gałęzi. Odrzucona zmiana zachowuje stan. Identyfikator sesji może się powtarzać w różnych panelach.
- Avalonia Headless potwierdziła drag 50% → 67%, klawiaturę 69%, powrót fokusu i zachowanie istniejących kontrolek.
- Native AOT **PASS**. Przebieg potwierdził cztery panele w dwóch kolumnach i dwóch rzędach, dwie sesje CMD oraz dwa dodatkowe widoki obserwujące. Przejęcie zmieniło epokę. Tekst i Enter doszły do właściwego PTY. Zamiana i przeniesienie zachowały połączenie. Odłączenie nie zmieniło PID, a sprzątanie zakończyło syntetyczne sesje. [Raport](panes.txt).
- Pierwsze przebiegi przekroczyły czas oczekiwania na przeniesienie. Zachowano [pierwszą awarię](first-panes.txt). Naprawiono przejściową aktywację podczas ponownego łączenia kontrolek. Próba czeka teraz na faktyczną pozycję docelową po zamianie, zanim oceni przeniesienie.

Paczka `artifacts/IT-0014-verified/app`. W trybie lab `AL.Desktop.exe --workspace-probe <nowy-raport.txt>` tworzy własną instancję hosta. Zdarzenia klawiatury są generowane programowo. Natywne mieszane DPI, IME, awaria układu czterech paneli i pełny pomiar opóźnień pozostają otwarte. Okno dziedziczy zadany motyw oraz profil i domenę nowych sesji w chwili otwarcia. Inspektor działa dla wybranego panelu. Wklejanie wielowierszowe pozostaje w widoku głównym. Zapis i odtworzenie układu przechodzą do [IT-0015](../../plans/IT-0015-P1.md).

[Automatyczna regresja](regression/summary.json) zwróciła PASS dla wszystkich pięciu prób i zweryfikowała 18 plików app oraz 21 plików lab.
