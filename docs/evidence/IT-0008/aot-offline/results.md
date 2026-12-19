# IT-0008/AL — test pojedynczego EXE na Windows x64

**Lokalna kontrola narzędzia zakończona. AOT-01 nadal otwarte.** Próba na udokumentowanym świeżym obrazie bez współdzielonego runtime .NET ma status NOT RUN. Nie uruchamiano maszyny wirtualnej ani Windows Sandbox. [Rekord lokalny](local-image.json) identyfikuje kontrolny host z Windows 10 IoTEnterpriseS 19044.6937. Pochodzenie obrazu instalacyjnego tego hosta jest nieznane.

[Test-Standalone.ps1](../../../../tools/aot-offline/Test-Standalone.ps1) wykonano w 64-bitowym Windows PowerShell 5.1.19041.6926. Użyto pliku z niezależnej publikacji `aot-review/aot/publish/AL.AotProbe/release_win-x64/AL.AotProbe.exe`. Oczekiwany skrót pochodzi z [wiersza 16 wcześniejszej weryfikacji](../../IT-0002/review-aot.log#L16). To inna publikacja niż wpis AOT w manifeście attempt-02. Nie przenoszono DLL ani plików konfiguracji i nie dołączono binariów do repozytorium.

| Kontrola | Kod skryptu | Obserwacja |
|---|---:|---|
| [Ostatnią cyfrę szesnastkową F zamieniono na 0](bad-hash.json) | 2 | HASH_MISMATCH, brak kopii roboczej i uruchomień |
| [Zgodny SHA-256](local.json) | 0 | CASES_MATCH, oba przypadki zaliczone |
| Jako opis obrazu podano local.json bez wymaganego pola imageId na poziomie głównym | 1 | Missing or inconsistent image documentation, przed utworzeniem raportu i uruchomieniem |

Przy wejściu `{"Columns":80,"Rows":24}` EXE zwrócił 0 i na stdout wypisał `cells=1920 overflow=rejected reuse=ok reflection=off`. Dla `{"Columns":0,"Rows":24}` zwrócił 2 i `invalid_grid` na stderr. Pozostałe strumienie były puste. Oczekiwania wynikają z [IT-0002](../../IT-0002/al/results.md). Kody w tabeli dotyczą procesu powershell.exe zebrane bezpośrednio przez proces nadrzędny. Zewnętrzny wrapper może odwzorować kod niezerowy na 1.

Obie kontrole SHA wykazały `sharedRuntimeObserved=true`. Znaleziono Microsoft.NETCore.App w katalogach Program Files oraz wpisy sharedfx w rejestrze dla wersji 8, 9 i 10. Dostępny był dotnet.exe w PATH. Zmienne DOTNET_ROOT nie były ustawione. Brak takich zmiennych nie dowodzi braku runtime.

## Jak użyć na osobnym obrazie

1. Zachować identyfikator i udokumentowane źródło obrazu, np. skrót instalatora oraz wskazanie kontrolowanego obrazu po instalacji. W pliku JSON UTF-8 podać `imageId`, `source`, `kind` równe `fresh-image`, `build` w postaci CurrentBuildNumber.UBR i `edition` zgodne z EditionID. [Lokalny przykład](local-image.json) pokazuje schemat. Nie używać jego identyfikatora dla innego środowiska. Skrypt sprawdza obecność pól oraz zgodność wersji i edycji z HKLM. Dokumentacja pochodzenia wymaga osobnego sprawdzenia.
2. Na kontrolowany Windows x64 z dopuszczonym Windows PowerShell 5.1 przenieść skrypt, rekord obrazu i sam natywny EXE. Użyć SHA-256 z zaufanego manifestu właściwej publikacji. Poniższe polecenie dotyczy wyłącznie opisanej publikacji `aot-review`. Katalog nadrzędny raportu musi istnieć, a plik docelowy musi być nowy. Do testu offline nie jest potrzebne instalowanie SDK, PowerShell 7 ani RTK.

```powershell
powershell.exe -NoProfile -NonInteractive -File .\Test-Standalone.ps1 -Exe .\AL.AotProbe.exe -ExpectedSha256 60D050E70E2E916A693F2E580F269BB3EE5145C133AEF7FD3E13A393DB8A207F -ImageRecord .\image.json -Report .\report.json
```

3. Skrypt najpierw sprawdza skrót źródła. Do nowego katalogu TEMP trafia tylko EXE. Drugie sprawdzenie dotyczy kopii, która pozostaje otwarta do odczytu podczas testu. Każdy proces dostaje jedno wejście JSON i EOF. Limit oczekiwania na proces wynosi 10 s, na odczyt każdego strumienia 2 s, na zakończenie własnego procesu po błędzie 5 s. Po testach skrypt usuwa swoją kopię i pusty katalog. Nie zmienia rejestru ani konfiguracji .NET.
4. Zachować raport, kod procesu oraz dowód pochodzenia obrazu. Porównać katalogi instalacyjne, ścieżki z DOTNET_ROOT i PATH oraz 32- i 64-bitowy widok HKLM dla dotnet Setup InstalledVersions. Skrypt zapisuje etykiety ścieżek zamiast prywatnych katalogów. `sharedRuntimeObserved=false` oznacza wyłącznie brak znalezionych wersji Microsoft.NETCore.App. Nie wyklucza instalacji niestandardowej. Wbudowany .NET Framework Windows PowerShell to odrębne środowisko. Kod 0 potwierdza jedynie dwa przypadki funkcjonalne. Raport zawsze zachowuje `AOT-01 OPEN`.

Skrót kontrolowanego skryptu SHA-256 wynosi `B0A9FA7479E5A5E144FBAE934F830F265FEE2CABE52818C5BAE38B13ED54B666`. Inwentaryzacja środowiska, sprawdzanie skrótu i wykonanie przypadków mają odrębne funkcje. Zmiana źródeł informacji o instalacji nie wymaga zmiany sposobu uruchomienia EXE.
