# S3 · pełna sesja po odłączeniu i zmiana hosta

Windows x64 · 19.12.2026 · Native AOT · `artifacts/AVALONIA-S3-4ea75a139c3f489abd94b40e2e77ce55`

[Zakres i dalsze próby](acceptance.md) · [Przebieg prac](../S2/checkpoints.md) · [Graf](../../../plans/AVALONIA-SESSIONS-S0-S4.md)

## Uruchomienie

Zestaw D1–D4 oraz testy JS i narzędzi wykonano według [V7](../../../plans/AVALONIA-G2V-V4-V7.md). Polecenia L dla tej próby znajdują się poniżej. Do ponownego pomiaru użyć nowych nazw katalogów.

```powershell
$stage = 'artifacts/AVALONIA-S3-4ea75a139c3f489abd94b40e2e77ce55'
$report = 'artifacts/AVALONIA-S3-tests-4ea75a139c3f489abd94b40e2e77ce55'
rtk proxy python -B tools/r02/publish.py $stage --tests
rtk proxy python -B tools/r02/regression.py $stage $report
rtk proxy python -B tests/Integration/WindowRecovery/run.py (Join-Path $stage 'lab')
rtk proxy python -B tools/r02/current_release.py --check $stage
```

## Weryfikacja

- [D1–D4](quick.txt) · [pełna regresja 8/8](summary.json) · [WindowRecovery](WindowRecovery.txt). W tym 6 testów JS, 9 narzędziowych oraz DesktopDpi ze skalowaniem 1, 1,5 i 2.
- [Uruchomienie i wznowienie](snapshot.txt) · [katalog](sessions.png). P1 sprawdza tworzenie i odłączenie z anulowaniem. P2 izoluje A i B i obejmuje zamknięcie przed upływem opóźnienia automatycznego zapisu. P4 obejmuje nieaktualny plan zastosowany po wymianie hosta, brak automatycznego startu i jawny start jednego profilu.
- [P3 na żywo](workspace.txt) · [przed przeniesieniem](full-session.png) · [po powrocie](returned.png) · [po ponownym otwarciu](resumed.png). [Lista powiązań](bindings.txt) ma jeden WorkspaceId, dwa ScreenId, pięć PaneId i cztery różne pary generacja i ID terminala. Oba widoki logów na różnych ekranach odnoszą się do tego samego PID. Po wznowieniu wszystkie panele obserwują.
- Pierwsze [7/8](first-summary.json) · [pierwsza rozbieżność](first-failure.txt). Po dodaniu Save and detach próba PreviewProbe.CheckWindowLifecycleAsync oczekiwała automatycznego odłączenia. Poprawiona próba sprawdza pojawienie się okna potwierdzenia, klika przycisk i nadal wymaga odłączenia aktywnego ekranu. Test P1 osobno sprawdza anulowanie.
- L integrował kod i weryfikował próby. Luna przejrzała ruch ekranów i fokus. Sol przejrzał obsługę utraty połączenia. Po uwagach Sol stan panelu uwzględnia generację potwierdzoną przez jego połączenie, a podmiana widoku zachowuje fokus klawiatury. W P3 retry sprawdzana jest właściwość IsFocused. Recenzje obejmowały wybrane ścieżki.
- G2–G4 pozostają częściowe. Nie ma pomiaru wszystkich krótkotrwałych startów i testu utraty hosta po pierwszym udanym dołączeniu. Osobno pozostają rzeczywista mysz, F11, ruch między monitorami i pełne drzewo w sidebarze.
- Na obrazie po wznowieniu dolny lewy panel pokazuje tekst powitalny mimo połączenia obserwatora. Próba sprawdza właściciela, PID, uprawnienie, układ i fokus. Nie czeka na narysowanie pierwszej ramki każdego PTY. Następna zmiana w PaneWorkspaceProbe.Screens.CheckFullSessionAsync powinna odczekać do wyświetlenia wspólnego znacznika na obu widokach logów i dopiero wtedy zapisać obraz.
- Na paczce 4ea75a13 wykonano pojedynczą pełną regresję. Do G4 pozostają drugie pełne R, cztery dodatkowe pary preview i workspace-probe oraz powtórzenie wariantu przeciążenia na tych binariach. Wcześniejsza próba przeciążenia [S1](../S1/results.md) dotyczy innej paczki.
