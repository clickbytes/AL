# IT-0003 · Devolutions.Terminal.Control 2027.1.0

2026-12-18 · Przed próbą. Hipoteza: sam Core z przypiętej paczki pozwala użyć publicznego API do odtworzenia wejść [próby XTerm.NET](../vt/plan.md) bez uruchamiania GUI i transportu. Zweryfikować skrót paczki z [porównaniem](../vt-comparison.md) i zależności Core. Kompilację i publikacje wykonać w TEMP, po restore bez odpytywania zdalnych źródeł. Nie tłumić ostrzeżeń IL.

Powtórzyć Ażółć w całości i po bajcie, SGR 31 i 0, MAIN / ALT / MAIN z DEC 1049 oraz powiększenie 20×5 do 30×8 z kontrolą rogów. O ile API pozwoli, odtworzyć nagrania PS i TUI 01 i 02 z resize oraz sprawdzić widoczność znaczników z Steps. Odnotować rolę dekodera, obsługę fragmentacji, różnice między managed i Native AOT win-x64, koszt publikacji i rozmiar artefaktów. Porównywać obserwacje wspólne, nie utożsamiać stanu parsera z renderowaniem. Przy braku dostępu do stanu bez UI zapisać blokadę bez wprowadzania wewnętrznych obejść.
