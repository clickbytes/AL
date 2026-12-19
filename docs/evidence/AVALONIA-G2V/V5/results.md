# V5 · sesje, inspektor i Resources

Windows Native AOT · Carbon · 19.12.2026 · [Plan](../../../plans/AVALONIA-G2V-V4-V7.md)

| Narzędzie | Makieta | PowerShell na Windows |
|---|---|---|
| Sesje | [JS](js-sidebar.png) | [Avalonia](sidebar.png) |
| Inspektor | [JS](js-inspector.png) | [Writer](inspector.png), [obserwator](observer.png) |
| Resources | [JS](js-resources.png) | [Avalonia](resources.png) |

[Regresja](summary.json) 8/8, [izolacja](workspace.txt) i [WindowRecovery](WindowRecovery.txt) PASS. D1–D4 objęły także inspektor przy 740 × 440 i 100/150/200%. Po zmianie kontenera test DPI wybiera SessionTabStrip. Pierwsze R cd60b149 nie znalazło kontrolki przed układem. W b43a19fc wystąpił timeout przejęcia, a powtórzenie wykazało brak gotowego drzewa po otwarciu z ALC. W dfd7de44 test czeka na właściwą operację i przelicza układ, a każdy etap przejęcia ma własną diagnostykę.

Próby sprawdziły dokowanie 216/232 DIP, nakładki przy 759 i 760 DIP, powrót przy 761 i 1040, CPU 500 → 375 → 500 bp suwakiem i 500 → 350 → 500 przez Commands, blokadę edycji dla obserwatora i zachowanie właściciela po powrocie z Resources. Stary odczyt jest unieważniany przy zmianie celu i potwierdzonym zapisie. Wymuszona odwrotna kolejność odpowiedzi wymaga jeszcze osobnej próby. Host udostępnia sloty oraz limity sesji. Brakuje powiązania sesji z domeną i danych CPU całej maszyny. Zamiast danych demonstracyjnych widoczne są stany dostępności. Pozostaje różnica kształtu suwaka i wyróżnienia sekcji względem JS. Następny krok V6.0.
