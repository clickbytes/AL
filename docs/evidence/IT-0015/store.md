# IT-0015 · magazyn migawek

19 grudnia 2026. Warstwa `AL.Workspaces` zapisuje wersjonowane migawki jako rekordy SQLite i planuje przywrócenie bez wykonywania operacji na hoście. P1 i P2 zweryfikowano dla biblioteki i narzędzia testowego Windows x64. Podłączenie zapisu i odczytu do okna Desktop pozostaje w P3.

- PASS w zarządzanym Release i w opublikowanym Windows Native AOT. Próby objęły zapis i odczyt, rozróżnienie stanów sesji, niezmienność rekordu, awarię migracji v1 → v2 z odzyskaniem wcześniejszego zapisu, odczyt w przyszłej wersji bazy bez zapisu, wybór starszej zgodnej migawki i pominięcie pól prywatnych.
- Microsoft.Data.Sqlite.Core 10.0.8, SQLitePCLRaw provider 3.0.5 i SQLite 3.53.4 są przypięte. Pierwsza próba przywrócenia starszego pakietu natywnego 2.1.11 zwróciła NU1903. Zależność zaktualizowano i nie wyłączano sprawdzenia.
- P4 nadal obejmuje pełny dysk, restart, odtworzenie w Desktop i walidację po utracie właściciela. Stan osobnego Native AOT Linux wymaga próby na Linuksie.

[Testy](../../../tests/Unit/AL.Workspaces.Tests/Program.cs) · [Kontrakt](../../plans/IT-0015-P1.md).
