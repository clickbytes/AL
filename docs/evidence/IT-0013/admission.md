# IT-0013 · GOV1 rezerwacja zasobów

19 grudnia 2026. Model `ResourceAdmission` ewidencjonuje żądany budżet CPU w punktach bazowych hosta, bajty pamięci oraz liczbę procesów. Jeden właściciel pod blokadą sprawdza limity sesji, domeny i root oraz aktualizuje rezerwację. Wartość efektywna sufitu domeny ogranicza się do mniejszego z sufitu domeny i root. Odmowa pozostawia stan bez zmian. Rezerwacja ma token odrębny od ID sesji.

Testy Release z przypiętym ModuleApps `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e` przeszły. Pokryły niezmienność przy odmowie, górne wartości liczbowe, zmianę budżetu, stary token, 128 równoległych rezerwacji i 32 wyścigi przyjęcia z obniżeniem limitu. [Testy](../../../tests/Unit/AL.ResourceAdmission.Tests/Program.cs).

~~~powershell
rtk proxy dotnet run --project tests/Unit/AL.ResourceAdmission.Tests -c Release "-p:ModuleAppsRoot=$moduleAppsRoot"
~~~

Te wartości są księgowe. GOV2 ma połączyć pomiar i obowiązujący limit systemu z żądaniem, zachowując różnice między nimi. Model jest teraz w AL.Resources. Host rezerwuje pełne 500 bp na sesję aż do jej zakończenia, również po ustawieniu niższego limitu. Próby jednej domeny i testy cyklu życia przeszły. Integracja dynamicznych budżetów domen i pełny GOV4 pozostają otwarte. [Dowody](results.md).
