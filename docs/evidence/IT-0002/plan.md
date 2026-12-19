# IT-0002 — AOT i pierwszy automatyczny import

2026-12-18 · [Wejścia](../IT-0001/results.md) · [Kryteria](../../ROADMAP.md#start)

1. AL/01. W spikes/AL.AotProbe zbudować win-x64 na SDK 10.0.403. Użyć przypiętych kontraktów ModuleApps, dwóch statycznych modułów query/event, kontekstu JSON i ograniczonego kanału. Hipoteza: jawna kompozycja wystarczy bez dynamicznego hosta. Porównać opublikowane managed i Native AOT na tych samych wejściach. Sprawdzić odmowę nadmiaru, negatywne wejście, brak reflection fallback i diagnostykę kompilacji. Wylistować natywne zależności. Uruchomienie na systemie bez .NET wymaga osobnego dowodu.
2. SG/01. Minimalny lokalny importer w tools/SoftwareGraph, C# .NET 10. Przetworzyć przypięty START.MD bez dostępu do wzorca na wejściu. Oczekujemy 12 etapów, 27 kryteriów §14.2, zgodności zakresów R00 z wzorcem, identycznych wyników powtórzeń i diagnostyki uszkodzonej relacji. Odseparować adnotacje ręczne od odczytu dokumentu. Przetestować kopię po zmianie linii i powtórzonym ID.
3. CG/01. Na źródłach z CG00 sprawdzić dla C#, Rust, Python i TypeScript faktyczną dostępność ekstrakcji i ograniczenia semantyczne. Użyć małych wejść bez zakładania indeksu. Sprawdzić przynajmniej jedno wywołanie lub alias w każdym języku.
4. EVAL. Prowadzący powtarza uruchomienia, porównuje liczności, treści i przypadki błędne. Zapisać wyniki oddzielnie. Przy niezgodności odtworzyć minimalną przyczynę i zachować oba wyniki. Prace są lokalne. Zamknięcie SG01 i CG01 jest niezależne od AOT-01.
