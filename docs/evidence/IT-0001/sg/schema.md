# SG/01 — ręczny wzorzec R00

[Wzorzec](reference.json) i [przypadek błędny](invalid.json) opisują stan przed próbami AL. To lokalna propozycja wymiany dla [pilotażu](../../../SOFTWAREGRAPH.md), bez zmian w ERF. Ręcznie dobrano rekordy, granice fragmentów i relacje. Narzędzia policzyły offsety i skróty.

## Kontrakt SG00/1

Obiekt JSON w UTF-8 ma wymagane pola `schema` równe `SG00/1`, `snapshot` (SHA-256 całego [START.MD](../../../../START.MD) w wersji 1.4) i `records` (tablica obiektów). Każdy rekord zawiera

- `id` — unikalny w snapshotcie, niepusty tekst `AL/<rodzaj>/<klucz>`, z uwzględnieniem wielkości liter. Zmiana nagłówka, kolejności lub nazwy nie zmienia ID. Kluczem odczytu jest para snapshot i ID.
- `kind` i `status` — tekst z tabeli poniżej.
- `source` — obiekt z polami tekstowymi `path` (od korzenia projektu), `section`, `heading` (cały wiersz Markdown z prefiksem), `text`, `sha256` oraz polem `item` (liczba 1–6, tekst `exit`, `commit` lub kod kryterium). Liczby całkowite `start`, `end` wyznaczają zakres bajtów od zera, z wyłącznym końcem. Wymagać `0 ≤ start < end ≤ rozmiar`. Cały wiersz bez CRLF, łącznie z końcową spacją w pkt 1. Odczytać bajty przed dekodowaniem. UTF-8 wycinka ma dawać dokładnie `text`. Oba rodzaje skrótów zapisywać jako 64 małe cyfry szesnastkowe. Zmiana końców linii wymaga innego snapshotu.
- `evidence` — w tym wzorcu zawsze pusta tablica. Brak przypisanego dowodu pozostawia wynik nieustalony. Historyczne pomiary ModuleApps nie zaliczają prób AL.

| kind | status | Dodatkowe wymagania |
|---|---|---|
| Dependency | PINNED | Wersja i commit w źródle §2.2 |
| Task | PLANNED | `depends_on`, `requires`. Dla pkt 4 także `constraints` jako tablica tekstów |
| Milestone | PLANNED | `depends_on`, `requires` i tekst bramki w źródle |
| AcceptanceCriterion | DEFINED | Kod w `source.item`, warunek w wierszu §14.2 |
| TestCase | PLANNED | `for_task`, `verifies`, `expect` (tekst proponowanej obserwacji) |

## Relacje i zakres adnotacji

Kierunek prowadzi od rekordu do celu. `for_task` wskazuje jedno ID zadania. Pozostałe relacje są tablicami różnych ID. `depends_on` prowadzi do Task albo Dependency. `requires` wskazuje wymagane AcceptanceCriterion, `verifies` wskazuje kryteria badane przez TestCase. Każda krawędź obowiązuje w jednym snapshotcie i dziedziczy źródło rekordu. Poniższe uzupełnienia są ręczną interpretacją [roadmapy](../../../ROADMAP.md#start). Dosłowną treść zachowuje `source.text`.

| Źródło | Ręczne powiązanie i uzasadnienie |
|---|---|
| §13/R00 pkt 1 | Jedyny start po przypięciu Dependency z §2.2. PINNED określa rewizję, odtworzenie testów pozostaje zadaniem. |
| Pkt 2, 3 i 5 | IT-0002 i 03 zależą od 01, IT-0006 od 02 i 03. Stąd AOT-01, PTY-01 i IPC-01. Sam pomiar przepływu nie wystarczy do zaliczenia IPC-01. |
| Pkt 4 | IT-0004 i 05 ujęte razem po pkt 3. Zadanie i próba integracyjna obejmują SESS-01, GOV-01, GOV-02 i GOV-03. Przypisanie przed wznowieniem według §8.3, znacznik błędu według IT-0004. |
| Pkt 6 i exit | ADR zbiera wyniki pkt 4 i 5, pośrednio pkt 1–3. Bramka zależy od ADR i wymienia bezpośrednio cztery kody sesji. |

**Odczyt bramki.** Zacząć od pełnego tekstu exit, w tym uruchomienia opublikowanego AOT z typowaną operacją i zachowania surowych logów. Zebrać `requires` z bramki oraz rekurencyjnie ze wszystkich celów `depends_on`. Ścieżka exit → 6 → 5 → 2 daje AOT-01, exit → 6 → 4 → 3 daje PTY-01. Po usunięciu powtórzeń otrzymujemy siedem kryteriów zakresu prac. Tylko cztery kody są dosłownie wymienione w exit. Sama lista nie wystarcza do decyzji o odbiorze.

Próby dzielą kotwicę pkt 4. Po udanym przypisaniu należy odłączyć widok i sprawdzić awarię klienta. Nowy klient ma potwierdzić ciągłość właściciela, generacji i procesu, postęp licznika i działanie wejścia. Dopiero jawne zamknięcie kończy drzewo. Mierzyć CPU całej obciążonej grupy z ustalonym wcześniej oknem i tolerancją oraz commit tego samego drzewa. Osobna próba stopniowych alokacji z GOV-03 uzupełnia pomiar w żywej sesji. Wymuszona odmowa przypisania z GOV-02 wymaga osobnego startu, jawnego błędu i braku skutku ubocznego. Sama nieobecność znacznika bez dowodu uruchomienia próby niczego nie rozstrzyga.

## Walidacja i odpowiedzialności

1. Sprawdzić snapshot, granice, treść, skróty i pola. Zbudować mapę ID z odrzuceniem duplikatów przed sprawdzeniem odwołań.
2. Sprawdzić każdy cel i typ, również przy odwołaniu w przód. Raportować ID źródłowe, nazwę relacji i cel. Osobno wykrywać cykle w `depends_on`. Nie tworzyć zastępczych rekordów.
3. Porównać zestawy ID, treść i krawędzie po dwóch importach tego samego wejścia. Rozdzielić ekstrakcję wierszy od ręcznych adnotacji. Zmiany treści i niejednoznaczne dopasowania skierować do przeglądu.

Parser odpowiada za źródła, walidator za spójność, a profil SoftwareGraph za ocenę kryteriów. Przyszłe wykonanie TestRun ma wiązać konkretną próbę i jej wejścia z Evidence przez `produces`. Ocena korzysta z wyników i logów. Adapter CodeGraph może wskazać kandydata na test. Zmiana sposobu pobrania symboli nie powinna zmieniać reguł oceny.

**Syntetyczne porównanie ResearchGraph.** Hipoteza `RG/H1` przewiduje krótsze opóźnienie po zmianie bufora. Prerejestracja `RG/P1` ustala próg 10%, eksperyment `RG/E1` daje obserwację 2%. Wspólne są ID, rewizje, źródła i rozdzielenie planu od obserwacji. ResearchGraph zachowuje wynik negatywny i osobną decyzję autora o dalszej pracy. Ocena testu AL nie podejmuje tej decyzji.

## Kontrola autora · 2026-12-18

Ręcznie porównano pkt 1–6 i exit z §13, przypięcie z §2.2 i siedem kodów z §14.2. Po wyznaczeniu zakresów w Pythonie ponownie odczytano pliki w Node.js przez Buffer i SHA-256. W obu plikach zgodne 18/18 rekordów (15 różnych fragmentów), nagłówki, granice wierszy, tekst i skróty. Snapshot `6601389b9a0fac6db0d5fa9d48fdf13060e914d166232265425c3bf7876194a7`.

| Plik | Relacje | Brakujące cele |
|---|---:|---|
| reference.json | 29 | 0 |
| invalid.json | 29 | 1 — `AL/test/R00-denied` → `verifies[0]` → `AL/criterion/GOV-99` |

Porównanie plików przez `rtk proxy git diff --no-index --unified=0 docs/evidence/IT-0001/sg/reference.json docs/evidence/IT-0001/sg/invalid.json` wykazało jedną zamianę GOV-02 na GOV-99. Kontrola wzorca nie zastępuje testu importera w IT-0002.
