# IT-0003 — wybór kandydata do próby VT

2026-12-18. Porównano deklaracje i pliki lib/net10.0 trzech paczek NuGet. Kryterium pierwszej próby to utrzymanie stanu VT w procesie bez GUI, podanie własnego strumienia ConPTY i możliwość publikacji AOT.

- [AvaloniaTerminal 1.0.0](https://www.nuget.org/packages/AvaloniaTerminal/1.0.0) · MIT · commit `eff6ca1abab2d025e43e816966e782f62bfa9d11` · SHA-256 `53a443aa4c45fb0444b8bd2083b7608edbe2d30e12c92bd2ca2cb42e6722ca4e`
- [Devolutions.Terminal.Control 2027.1.0](https://www.nuget.org/packages/Devolutions.Terminal.Control/2027.1.0) · MIT · commit `c91db1b95501958c8e7c860e5a20456f5241b683` · SHA-256 `5f1ae5767013c4681a79d87225b04cf1c01fff8f2de47d3977e19a302b219de4`
- [XTerm.NET 3.0.3](https://www.nuget.org/packages/XTerm.NET/3.0.3) · MIT · commit `7dd51ba34c6c766c5b62096d746074cf627d2ef1` · SHA-256 `4c72183ec5b428da4b523483f1a2fe001ee8ed7a71118b5e3780a2de26d03ce1`

Skróty oryginalnych bajtów archiwów pobranych z api.nuget.org/v3-flatcontainer. Licencje i identyfikatory źródeł odczytano z nuspec.

| Kandydat | Zawartość | Konsekwencja dla AL |
|---|---|---|
| XTerm.NET | Jedna biblioteka, bez zależności NuGet. | Pierwsza próba parsera bez GUI. AL utrzymuje transport, mapuje komórki do renderera i mierzy koszty zapisu ekranu. Zachować informacje o składnikach zewnętrznych. |
| AvaloniaTerminal | Zależności Avalonia 12.0.1 i XTerm.NET 1.0.12. | Kontrolka korzysta z tej samej rodziny silnika. W R02 sprawdzić zgodność API z wybraną wersją oraz możliwość zasilania zdalnym stanem bez drugiego parsera. |
| Devolutions.Terminal.Control | Core, Control, Connection, Render i Settings. Zależności m.in. Avalonia 12.1.1, SkiaSharp i Microsoft.Windows.Console.ConPTY. | Niezależny parser i gotowe komponenty graficzne. Przed przyjęciem zmierzyć narzut paczki oraz sprawdzić granice między Core, transportem i UI. |

[Protokół prób odtwarzania](vt/plan.md). Metadane pakietów wystarczają do określenia zakresu integracji. Przed decyzją w IT-0008 uwzględnić wyniki na wspólnych sekwencjach VT, stabilność API, koszty renderowania i wymagania licencji składników zależnych.
