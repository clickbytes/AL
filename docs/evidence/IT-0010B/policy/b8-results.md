# P5 · diagnostyka IPC w wydaniu b8

[Plan](diagnostics-plan.md) · [Raport](selfcheck-b8.json) · [Ocena niezależna](../review/auth-b8.md) · [Manifest](../run-b8/manifest.json)

Pierwszy [przebieg deweloperski](b8-dev1.log) zakończył się błędem runtime_failure przy domyślnym rozmiarze buforów lokalnej pary potoków. Próba zapisuje całą ramkę przed rozpoczęciem odczytu. Po ustawieniu pojemności obu buforów na limit ramki wraz z czterobajtowym nagłówkiem, tak jak w nasłuchu brokera, [ponowienie](b8-dev2.log) przeszło. Nie zmieniano formatu ani granicy rozmiaru.

Na opublikowanym managed, AOT oraz samodzielnym EXE AOT wszystkie trzy stałe próby miały oczekiwany wynik. Wpisy dotyczą osobnych połączeń prywatnych w obrębie jednej generacji na uruchomienie. Oba końce potoku należą do procesu diagnostycznego.

| Powód odmowy | Przed | Po odmowie | Po poprawnym pomiarze |
|---|---:|---:|---:|
| Niepoprawny JSON | 0 | 0 | 1 |
| Rozmiar 4097 | 1 | 1 | 2 |
| Niezgodny PID | 2 | 2 | 3 |

Uzupełniająca kontrola [dwóch różnych publikacji](../peers-b8.log) dała po sześć odmów i poprawne użycie generacji. [Próba nadzorcy](b8.jsonl) dała [24 zgody, 36 odmów i dwa odrzucone uruchomienia bez potoku sterowania](b8.log). W b8 kod diagnostyczny sprawdzał brak efektu, ale nie wymagał sprawdzenia EOF dla wadliwych ramek, a oczekiwany kod niezgodnego PID mógłby pochodzić z wyjątku przed odpowiedzią po ewentualnej przyszłej zmianie. W b9 sprawdzamy jawnie EOF w dwóch pierwszych przypadkach oraz kod dopiero po odczytaniu i zweryfikowaniu odpowiedzi w trzecim. [Pierwsza próba b9](b9-dev1.log).
