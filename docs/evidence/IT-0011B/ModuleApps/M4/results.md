# M4 · wybór hostingu i integracja

[Raport z dziewięciu publikacji i decyzja](../../../../adr/SESSION-MODULE-HOST.md) · [Kod porównania](../../../../../spikes/ModuleAppsHosting/compare.py). Litery wariantów hostingu w ADR są niezależne od nazw wersji produktu w M5.

Wariant statyczny przeszedł po pięć uruchomień managed, strict oraz Native AOT. Próby Core i Hosting z domyślną serializacją refleksyjną zadziałały w managed. Wymóg serializacji bez refleksji wyeliminował obydwa warianty. Hosting uruchamiał też nasłuch HTTP.

[SessionModuleHost](../../../../../src/Apps/AL.SessionHost/Hosting/SessionModuleHost.cs) używa bezpośrednio AL.Modules.Core. Rozpoczyna pracę po wyborze właściciela. Moduł sterowania zależy od modułu odbierającego zdarzenia. Weryfikacja [15 tras](../../../../../src/Apps/AL.SessionHost/Hosting/SessionRoutes.cs) następuje przed uruchomieniem nasłuchu. Wyłączenie zatrzymuje przyjmowanie żądań, czeka na obsługę i zamyka procesy przed zakończeniem subskrypcji. Aplikacja nie uruchamia AL.Runtime w tle. AL.Runtime pozostaje odrębnym klientem wspólnego kodu kompozycji.

Przyjęte rozwiązanie wykorzystuje ModuleApps Abstractions 0.3.0 i własny statyczny routing v1. Nie importuje oficjalnego Runtime, Hosting ani stosu HTTP. Zależność AL.Modules.Core należy do wejść publikacji SessionHost. Zmiana zaplecza powoduje rozdzielenie generacji. Sprawdzono zarówno powrót do żywej powłoki przez poprzedniego klienta, jak i wymianę samego Desktop na zgodnym hoście.
