# IT-0011 K10 · wejście i odzyskanie ekranu w oknie Avalonia

Cztery uruchomienia testowego AL.Desktop Native AOT zakończyły się kodem 0. Każde otrzymało odrębny `AL_SESSION_INSTANCE` i zaczęło od pustej listy sesji. Zdarzenie `TextInput` przeszło przez rzeczywisty `TerminalView` i okno do konsoli. Fixture potwierdził odebranie polskich znaków, CJK i akcentu łączonego. Porównanie tekstu używa NFC. Zmiana rozmiaru okna zmieniła siatkę z 87×25 na 67×20. Ramka hosta i odpowiedź fixture zgłosiły ten sam nowy rozmiar.

W aktywnym buforze alternatywnym test podał `overflow`, poczekał na wyzerowanie kolejki wejścia, wysłał Enter i wstrzymał kontynuacje wątku UI. Drugi `SessionClient`, z tą samą generacją hosta i bez prawa zapisu, czekał na `OVERFLOW END 262144`. Offset kontrolera pozostał na 1481–1482 przez 31–32 ms, gdy offset obserwatora wzrósł o 262177. Po wznowieniu okno dostało ramkę z `Gap=true` i pustym ogonem zmian. Stopka pokazała „Some output was missed. Screen restored from the host.”. Test porównał ramkę odebraną w `Drawn` z niezależnym pełnym odczytem hosta. Zgadzały się offset, rozmiar, kursor, flagi, historia, wszystkie 20 przebiegów komórek i ich szerokości. Historia miała zero wpisów w tych próbach.

`alt-leave` przywróciło główny ekran ze wcześniejszym wynikiem pomiaru rozmiaru. Fixture potwierdził świeże wejście przez `KEY ACK AFTER-GAP`. Po rozpoczęciu cyklicznego wypisywania przez fixture i odrysowaniu `TICK 2` test podniósł `KeyDown` dla Ctrl+C. Wrócił prompt PowerShell, a nowe polecenie zwróciło `CTRL-RETURN`. Test zakończył tę sesję i sprawdził pustą listę.

## Odtworzenie

Z katalogu repozytorium, z katalogiem `lab` przygotowanym przez `tools/r02/publish.py --tests` dla badanego wydania:

```powershell
rtk proxy python -B tests/Integration/WindowRecovery/run.py "<katalog-etapu>/lab"
```

Skrypt tworzy prywatną kopię w katalogu tymczasowym, kopiuje bieżące źródła Desktop i jego zależności, dodaje wejście testowe i publikuje Desktop z zablokowanymi wersjami pakietów. Podmienia wyłącznie AL.Desktop.exe, ponownie zapisuje `session.images` przez `tools/r02/publish.py` i porównuje skróty hosta oraz fixture z oryginalnym `lab`. Trzy powtórzenia wykonały ten sam testowy EXE z nowymi instancjami hosta.

| Plik lub manifest | SHA-256 |
|---|---|
| AL.Desktop.exe, wejście testowe | `f8d74e456d16448c31ef800e5ca1c48683d2611f9c6b1e77828be8041f2ea38d` |
| AL.SessionHost.exe | `1c0f5c309e6954853c7d181f8269594bb80b5915c9f411d7381758c9925f8556` |
| TerminalFixture.exe | `2398321d254c93087853c65a36544f1617c56402a6770d66c512b4e8652e81fe` |
| session.images | `f45f19446bcb845c867ece2598c3e2bf131621371f67b87dbb2d425bb914fa3f` |
| desktop-inputs.json, kopia wejść przed dodaniem testu | `f2c2421688616a6d875f71f4b08d27e540f8ea8762d943c73b58b9898944cfd4` |
| test-inputs.json, kopia wejść po dodaniu testu | `faff8a722693cb0d9635ac5a9d3847da7931eae036a4c79cecab27f80ceacb32` |
| lab.json, prywatna kopia po aktualizacji manifestu | `c8d1a069e8794012e80aeb07b4367e000e8066fca52279c12e00b05a5d305375` |

Próba obejmuje programowe zdarzenia kierowane Avalonia, rozmiar okna ustawiony przez test i ramki z callbacku renderowania Skia. Hipotezy dotyczące wejścia sprzętowego, interakcji ze schowkiem, pikseli po kompozycji pulpitu, niepustej historii i identyczności pliku EXE z wydaniem pozostają poza zakresem. Host i fixture pochodzą z gotowego laboratorium rc06.
