# IT-0016 · przygotowanie DISC-01 i SESS-05

19 grudnia 2026. Przygotowano dwa moduły do podłączenia po stronie hosta i Desktop.

- DISC-01. Katalog wykrywa skonfigurowane CLI w ograniczonej liście PATH i PATHEXT. Opisuje pochodzenie oraz rodzaj pliku. Zatwierdzenie ponownie sprawdza aktualny wybór, odcisk i pochodzenie. Alias lub skrypt pośredni jest widoczny jako wykryty. Próba lokalna Windows wykryła 10 kandydatów bez uruchomienia plików. Testy obejmują rejestrację ręczną, zmianę pliku z tą samą datą i rozmiarem oraz zmianę kolejności PATH. [Testy DISC-01](../../../tests/Unit/AL.Discovery.Tests/Program.cs).
- SESS-05. Koordynator wiąże zgodę z wersją adaptera, profilem i kontekstem projektu. Rezerwacja atomowa pozwoliła syntetycznemu adapterowi na jeden start dla 20 współbieżnych żądań. Nieznany wynik oraz błąd finalizacji blokują kolejną próbę. [Testy SESS-05](../../../tests/Unit/AL.Discovery.Resume.Tests/Program.cs).

Integracja uruchamiania wymaga zatwierdzonego bezwzględnego programu, jawnych argumentów i katalogu, walidacji przez host oraz ochrony Job/PTY. Testy tego etapu użyją nieszkodliwego lokalnego CLI i syntetycznego programu do sprawdzenia argumentów. Trwała rezerwacja wznowienia, powiązanie z właścicielem i publicznie potwierdzony adapter pozostają otwarte. Żadnego rzeczywistego agenta z kontem użytkownika nie uruchamiano.
