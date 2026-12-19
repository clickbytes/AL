# IT-0010 · rezerwacje SG · plan przed próbą

15:37 UTC. [Plan wspólny](../plan.md). W SG04 istnieje atomowa publikacja przekazania z kontrolą poprzednika. Brak prawa wyłącznego do zadania ograniczonego czasem. Sprawdzamy osobny, lokalny rejestr na identyfikatorach z AL/R00, bez zmiany historii przekazań.

1. Zbudować SoftwareGraph w Release .NET 10 na Windows, artefakty poza repozytorium. Każdy test w pustym katalogu tymczasowym.
2. Trzy razy uruchomić 8 procesów CLI na tym samym zadaniu AL/task/R00-transport z wersją oczekiwaną 0. Zatrzymać start zapisu wspólną blokadą. W każdej rundzie spodziewamy się jednego sukcesu, siedmiu odmów i jednego zgodnego rekordu w wersji 1. Na niezależnym zadaniu rezerwacja ma się udać.
3. Przed terminem odmówić przejęcia i zapisu przez innego właściciela. Po terminie odmówić także posiadaczowi przed przejęciem. Powtórzyć wyścig po wygaśnięciu z wersją oczekiwaną 1. Sprawdzić odmowę dla starej wersji także przy zgodnym identyfikatorze właściciela. Oczekujemy dokładnie jednej publikacji SHA-256 z ośmiu konkurujących i trwałości wyniku przy ponowieniu. Każdą odmowę poza wyścigiem sprawdzić przez porównanie bajtów.
4. Sprawdzić wadliwe argumenty i zapis, wyjście poza katalog, dowiązania oraz opóźnienie na blokadzie. Przy błędzie brak nowego wyniku. Nie oceniać wydajności, tożsamości systemowej ani SG06–07. Zakres wyłączności to dokładny identyfikator zadania we wspólnym katalogu na lokalnym dysku. Zakładamy współpracujące procesy i poprawny zegar UTC.
