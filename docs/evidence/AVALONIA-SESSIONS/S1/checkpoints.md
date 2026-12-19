# S0–S1 · rejestr iteracji 19.12.2026

Czas UTC. Start 14:10:31. [Graf](../../../plans/AVALONIA-SESSIONS-S0-S4.md).

## 14:10–14:20 · S0, S1.A, S1.B, S1.L, S1.M

- L prześledził oba warianty zapisu. Stały identyfikator i pobranie wszystkich okien z lifetime.Windows mieszały konteksty. Ustalono jeden właścicielski WorkspaceId na okno oraz współdzielenie ID przy przeniesieniu i otwarciu układu. Zapis jest kolejkowany osobno według ID. Dane paneli są pobierane w wątku UI przed przekazaniem zapisu do SQLite.
- Luna dostarczyła drzewo ekranów i kodek. Sol wykrył wymóg jednoczesnej widoczności wszystkich kart, nieprawidłowy Move i przekroczenie limitu JSON dla 24 ekranów. Poprawiono walidację, ustawiono MaxDepth 32 i powtórzono próbę AOT na danych historycznych. Poprawna migawka v1 zachowuje wersję i domyślnie pokazuje aktywną kartę.
- Sol dostarczył katalog i migrację SQLite 2 → 3. Luna wskazała odczyt przyszłej wersji katalogu. Dodano odmowę i spójny odczyt. Sol zgłosił 25 przebiegów po 12 zapisów w świeżej bazie. Wspólny test obejmuje osobne połączenia i sprawdza ponowne odczyty.
- D1a ujawnił MissingMethodException w DesktopDpi po zmianie konstruktora. L przywrócił przeciążenie TerminalWindow(bool). D1b przeszedł D1–D4, testy JS i narzędzi. Pierwszą paczkę skierowano do R.
- Recenzja Luny ujawniła użycie Single() po wybraniu całego układu w starszym oknie paneli. Kolejny krok to wspólne otwieranie okien wraz z kontrolą własności i próbą ponownego odtworzenia. G1 jeszcze otwarte.

## 14:20–14:30 · wspólne odtworzenie i granica połączeń

- Próba ec3fc738 przeszła R i WindowRecovery. L scalił obie ścieżki otwarcia. W 6ae4fbc4 uruchomiono ponowne otwarcie pary okien bez zwolnienia starych obserwatorów. Oczekiwanie na dane przekroczyło 45 s. Kod hosta ma 12 par kanałów. Dwa połączenia na okno i dodatkowy klient próby dawały łącznie 15.
- W 3bc930df rozdzielono scenariusze. Dwa powtórzenia pod limitem działają, próba graniczna zwróciła raz timeout oczekiwania na Closed i raz poprawną odmowę. Sol wskazał możliwość ponownego wejścia w Close w obsłudze Closing oraz brak oczekiwania na zakończenie zwalniania okien po nieudanym odtworzeniu. Dodać potwierdzenie ponownej dostępności miejsca na hoście.
- W niezależnej próbie Vim zawiodło oczekiwanie na przejściowy napis [New]. Powtórzenie cztery razy na tej samej paczce dało dwa sukcesy i dwa takie same błędy. L zmienia warunek na echo pełnego polecenia i nazwę bufora pokazywaną w stałym pasku stanu Vima. Nadal wymagane pisanie przez terminal, izolacja Commands, przejęcie, Tab, zapis dokładnej zawartości i powrót do CMD.
- G1 pozostaje otwarte do ponownego D1–D4 oraz R, WindowRecovery i sprawdzenia odmowy połączenia.
