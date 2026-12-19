# Avalonia G1 · M0 · stan bazowy

19 grudnia 2026. Pierwszą dostawą jest puste okno Windows i jedna rzeczywista karta PowerShell w nowej ramie. Makieta określa układ i stany interfejsu. Tożsamość sesji, uprawnienie do wejścia, efekt polecenia i cykl życia procesu pochodzą z natywnego hosta. [Plan M0–G1](../../plans/AVALONIA-MOCKUP-FLOW.md).

## Przypięta makieta

Stan roboczy przy HEAD `b89d6784c4df10c170dab2042596da2d8b0b002f`. Makieta `docs/mockups/` była poza indeksem Git. Inwentarz obejmuje 76 plików i 329 793 bajty, w tym 7 plików CSS, 66 JavaScript oraz `index.html`, `README.md` i test regresji. SHA-256 kanonicznego inwentarza wynosi **`88addee073c3171bcef8f9d4a1f3f8722badfe4e2d4ba2742c2ed0dd221c7b9d`**. [Inwentarz per plik](mockup-inventory.txt) utrwala stan odniesienia.

| Kluczowy plik | SHA-256 |
| --- | --- |
| `index.html` | `4b117974be8bc0f511bc593dac5c894a1135b2d246f2ac4427f2d159b5e72778` |
| `css/tokens.css` | `52ee0632df58ac44e34be7fb1f5666807bc318ca63b92723bd1290ac5fc02d27` |
| `css/shell.css` | `e37dcdb76a6b61780a767ac3c3e0fbea84c483c8c64821f4c1afaa62f88b913a` |
| `css/composer.css` | `2e4f1737a08097df675e9363607611adb6d405a0e4847a784acb7a57c024c24d` |
| `js/app/scenarios.js` | `987eb85f9d06e79ddf1cb105ad0e36df4abc49375adb3bd1c416a3dcaae144ca` |
| `js/app/main.js` | `88cf7dc7324506be9a109f9bedd5241963e36ef16aae928ff177fbcc304c271d` |

```powershell
@'
from pathlib import Path
import hashlib
root = Path('docs/mockups')
rows = []
for path in root.rglob('*'):
    if path.is_file():
        data = path.read_bytes()
        rows.append((path.relative_to(root).as_posix(), len(data), hashlib.sha256(data).hexdigest()))
inventory = ''.join(f'{digest}  {size}  {name}\n' for name, size, digest in sorted(rows)).encode('utf-8')
print(len(rows), sum(size for _, size, _ in rows), hashlib.sha256(inventory).hexdigest())
'@ | rtk proxy python -
rtk proxy node --test docs/mockups/tests/regression.cjs
```

Regresja HTML przeszła 6/6. Osobny punkt SoftwareGraph zachowuje [bieżące przekazanie](../../handoffs/ebfa683a7f9d26cabd61c4aa3a7f9fc80e5c0d16c3e91e0cb56f0b4bce3d2538.json). Początkowe mapowanie powstało bez lokalnego indeksu. Podczas implementacji CodeGraph był już dostępny. Po wykryciu zmian zsynchronizowano indeks i sprawdzono powiązania nowej ramy z wyborem profilu oraz próbą otwarcia karty. Wyniki ograniczono do głównego projektu `src/`, ponieważ indeks udostępnia też zagnieżdżoną kopię `AL/`. [Status SG06 i SG07](../../ROADMAP.md).

## Widoki odniesienia

- **Otwarte robocze.** `index.html?start=working&theme=Carbon` w szerokim oknie otwiera przegląd i inspektor. Aktywna karta demonstracyjna ma trzy panele, a cel wejścia to PowerShell 7. To odniesienie dla górnego paska, czytelności obszarów i układu dolnego celu wejścia. Przeniesienie wielu paneli należy do M4, przeglądu i inspektora do M5.
- **Skupione w układzie roboczym.** W szerokim stanie roboczym zamknięto oba boczne obszary ich przyciskami, przy tym samym rozmiarze i tej samej aktywnej karcie. Przenosimy szeroki obszar terminala, obramowania i pasek stanu.
- **Pierwsze uruchomienie i jedna skupiona karta.** `index.html?start=empty&theme=Carbon` pokazuje pusty środek, zamknięte boki i brak celu wejścia. Kliknięcie **Open PowerShell 7** tworzy jedną demonstracyjną kartę, a cel zmienia się na PowerShell. [Puste okno 1040 × 680](mockup-first-run.png) · [Jedna skupiona karta 1040 × 680](mockup-focused.png).
- **Kontrola układu w 1440 × 900.** Chrome z DPR 1 zapisał wyłącznie prostokąt `#window`. `working-open.png`, `working-focused.png`, `empty.png` i `one-powershell.png` znajdują się w `%TEMP%\AL-AVALONIA-M0-d_70oufo`. Przegląd i inspektor były widoczne w pierwszej próbce, ukryte w pozostałych. To cztery obrazy makiety z danymi demonstracyjnymi.

Jasny `mockbar`, przełączanie okien symulacji i pole **Make it happen** pozostają w HTML. Obie referencje 1040 × 680 powstały przez przycięcie `#window` w widoku przeglądarki 1040 × 702 w Carbon. Próby przy widoku 1440 × 900 również obejmują wyłącznie `#window`. G1 obejmuje rzeczywiste działania i sygnały stanu. Powierzchnie Ask AL, Activity, Resources, Agents, Extensions i zdalne połączenia mają osobne etapy. [Zakres makiety](../../mockups/README.md).

## Stan natywnego okna i mapa operacji

Paczka bazowa `artifacts/IT-0017-provider-ready` przeszła regresję Native AOT 8/8. Weryfikacja manifestów objęła 20 plików app i 33 pliki lab. Baseline `preview` 1040 × 680 pokazuje dotychczasowe okno diagnostyczne. Wynik ustanawia bazę funkcjonalną przed zmianą ramy. [Raport](baseline-regression/summary.json) · [Natywny obraz bazowy](baseline-regression/preview/preview.png).

| Akcja w makiecie | Natywny punkt wejścia, uprawnienie i efekt | Odmowa i dowód G1 |
| --- | --- | --- |
| Wejście do pustego okna | `TerminalWindow.Opened` wywołuje `SessionController.StartAsync`. Katalog powłok i migawka listy pochodzą z hosta. Przy braku aktywnej sesji `RefreshWorkspace` pokazuje powitanie i `Browse sessions`. | Puste okno nie tworzy powłoki. Łączenie, brak instalacji powłoki i rozłączenie powinny mieć własny komunikat. |
| Nowa karta PowerShell | Przycisk `+`, `Ctrl+Shift+T` lub akcja palety wywołuje `TerminalWindow.NewTabAsync` → `SessionController.CreateAsync`. W próbie G1 przycisk `+` otwiera preferowany PowerShell. `WorkspaceTabs.Sync` nadaje lokalny `ViewId` i wiąże go z rzeczywistym `SessionId`. | Podczas zajętości lub rozłączenia akcja nie tworzy karty. Niedostępny profil wyświetla odmowę i pozostawia dotychczasową sesję. Nowa karta otrzymuje prompt i PID zwrócone przez hosta. |
| Fokus, wpisywanie i cel klawiszy | `SelectViewAsync` weryfikuje `ViewId`, dołącza przez `SessionController.AttachAsync` i kieruje fokus do `TerminalView`. Zapis wymaga `ActiveWriter` dla pary sesja–epoka i bieżącej aktywacji; otwarta paleta lub Commands blokują drogę wejścia do PTY. Stopka obecnie pokazuje rolę i komunikat hosta. | Obserwator i klient bez świeżego stanu nie piszą. W stopce pokazać bieżący cel albo brak uprawnienia. Sprawdzić Unicode oraz tożsamość sesji i aktywację po zamknięciu nakładki. |
| Zmiana rozmiaru, pełny ekran i powrót | `TerminalWindow.ToggleFullScreen` przełącza `WindowState` i przywraca poprzedni stan. `QueueResize` przechwytuje cel, a `SessionController.ResizeAsync` sprawdza aktualny cel i prawo do zapisu. | Obserwator i stary cel nie zmieniają siatki. Sprawdzić okno, maksymalizację, F11 i powrót przy zachowaniu tego samego PID i aktywnej sesji. |
| Odłączenie i późniejszy powrót | `CloseViewAsync(..., false)` odłącza kartę przez `SessionController.DetachAsync`; wybór sesji w przeglądzie prowadzi przez `SelectAsync` do `AttachAsync`. `TakeAsync` jest jawnym żądaniem prawa do wejścia. | Po odłączeniu widok znika, a tożsamość procesu pozostaje. Po powrocie potwierdzić ten sam `SessionId`, generację właściciela, PID i czas startu. Odróżnić obserwację od przejęcia pisania. |
| Zakończenie sesji | `CloseViewAsync(..., true)` sprawdza aktywny cel i epokę, pyta o potwierdzenie, następnie `SessionController.CloseAsync`. | Anulowanie lub utrata prawa nie kończy procesu. Po zatwierdzeniu kończy się wyłącznie testowa sesja. |

[Kompozycja okna](../../../src/AL.Desktop/TerminalWindow.Layout.cs) · [Akcje i skróty](../../../src/AL.Desktop/TerminalWindow.Commands.cs) · [Karty](../../../src/AL.Desktop/WorkspaceTabs.cs) · [Kontroler sesji](../../../src/AL.Desktop/SessionController.cs).

## Odbiór pierwszej używalnej klatki

1. Uruchomić nową paczkę Windows Native AOT z nowym `AL_SESSION_INSTANCE`, syntetycznym profilem i osobnym katalogiem wyników. Otworzyć puste okno i potwierdzić brak aktywnej sesji. Zestawić ujęcia 1040 × 680 ze wskazanymi referencjami Carbon.
2. Otworzyć preferowany PowerShell przyciskiem `+`. Zapisać osobno czas otwarcia pustej ramy i odstęp od kliknięcia do pierwszej narysowanej ramki z promptem oraz aktualnym prawem pisania. Na pierwszej używalnej klatce karta, terminal, fokus i czytelny cel klawiszy wskazują tę samą sesję. Wpisać syntetyczny tekst Unicode i potwierdzić rezultat w ramce PTY.
3. Zmienić rozmiar, zmaksymalizować, wejść w pełny ekran i wrócić. Sprawdzić aktualną siatkę oraz tożsamość celu wejścia. Następnie odłączyć widok, dołączyć do tej samej sesji i odczytać identyfikatory procesu. Zakończenie przeprowadzić wyłącznie na utworzonej sesji po jawnym zatwierdzeniu.
4. Zapisać obraz pustego i aktywnego okna, rezultat wejścia, siatkę, tożsamość procesu i odmowy. Powtórzyć [pełną regresję paczki Windows](../../VALIDATION.md). Osobno zaznaczyć, czy użyto zdarzeń Avalonia, klawiatury fizycznej i konkretnego DPI. G1 pozostaje otwarte do potwierdzenia na paczce z nową ramą.
