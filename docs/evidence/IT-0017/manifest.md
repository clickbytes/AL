# IT-0017 · próba manifestu rozszerzenia

19 grudnia 2026. Przygotowano samodzielny walidator `AL.Extensions`. Manifest jest ograniczonym dokumentem JSON z typowanymi metadanymi. Czytnik waliduje kompatybilność wersji hosta i protokołu, ścieżkę programu oraz schematów w pakiecie, deklaracje uprawnień, limity i identyfikatory operacji. Po walidacji rejestracja ma stan Dormant.

Próby Release i win-x64 Native AOT zaliczyły poprawny manifest, niezgodną wersję protokołu, duplikaty, ucieczkę poza katalog pakietu i dowiązania reparse w ścieżce. [Testy](../../../tests/Unit/AL.Extensions.Tests/Program.cs). Wersja początkowa odrzuca zewnętrzne zależności pakietów.

To dowód samodzielnej walidacji. Instalacja zatwierdzonego pakietu, ponowna walidacja przed startem, handshake, strumienie oraz cykl życia pozostają otwarte. [Kolejność](../../plans/IT-0017-R07.md).
