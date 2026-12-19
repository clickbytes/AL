# IT-0002 — przegląd wyników

2026-12-18 · [Plan](plan.md) · [Roadmapa](../../ROADMAP.md)

**Decyzja o dalszej pracy** — próbę publikacji i importu ukończono. AOT-01 jest PARTIAL do czasu powtórzenia na czystym Windows. Pozostałe prace R00 mogą postępować.

| Zakres | Wynik | Niezależna kontrola |
|---|---|---|
| [AOT i managed](al/results.md) | Dwa statyczne handlery oparte na kontraktach ModuleApps, kontrolowane przepełnienie i poprawne ponowne użycie kanału. | Drugi checkout z IT-0001, ponowne publikacje z instrukcji AL, [24/24 poprawne odpowiedzi](review-aot.log). Pełny host i dynamiczna rejestracja pozostają poza zakresem. |
| [Import §13 i §14.2](sg/results.md) | SG01 PASS. 12 etapów, 67 punktów i 27 kryteriów. | Niezależny odczyt 106 zakresów binarnych, 17/18 źródeł ręcznych zgodnych (jeden rekord z §2.2 poza zakresem). Dwa wywołania dały identyczny JSON. SHA-256 `f20c9760354b9399fc8ff9d28fad30feaf3fe2b9271caf8548cd76e0ab3a32b2`. |
| [CodeGraph](cg/results.md) | CG01 PASS w zakresie czterech próbek. | Dwa przebiegi bez indeksu, identyczne wyniki. Analizę i powtórkę wykonał prowadzący. |

**Usterka z przeglądu.** Przykładowy GOV-01 w bloku kodu wywoływał błąd duplikatu. Po wydzieleniu obsługi bloków Markdown ten sam przypadek daje 39 rekordów. Prawdziwy duplikat, brak R11, uszkodzony kod kryterium oraz nieistniejący GOV-99 są odrzucane. Sprawdzono BOM, LF i przesunięcie dokumentu. Rekordy wymagań pozostają oddzielone od deklaracji wykonania. Pełny wynik CLI udokumentowano w raporcie SG.

**Przekazanie.** W IT-0003 uruchomić planowanie z danymi wejściowymi SG00, porównać bajty w Git i na dysku, sprawdzić stabilność identyfikatorów oraz odtworzyć PTY-01. Zachować kontrakty jako jedyną zależność prototypu AOT od platformy do czasu decyzji R01.
