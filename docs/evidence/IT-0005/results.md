# IT-0005 — ciągłość potwierdzona, pamięć wymaga rozstrzygnięcia

2026-12-18 · [Plan](plan.md) · [AL](al/results.md) · [SG04](sg/results.md) · [CG04](cg/results.md) · [Ocena A/B](eval/score-b.md)

| Kryterium | Stan | Dowód i ograniczenie |
|---|---|---|
| SESS-01 | PASS w próbie | [Drugi build](review/session.json) również potwierdził trzy podłączenia. Właściciel zachował PTY i job. Klienci otrzymali metadane od niego przez osobne przekierowane strumienie. Dane świadczą o ciągłości procesu i wejścia. Restart właściciela to odrębny scenariusz. |
| GOV-01 | PASS w oknie | 3 × 5% i 3 × 15%, mediany 4,694% oraz 13,393%. Przeliczenie z surowych czasów job daje różnicę 8,699 pp. Sprawdzono na hoście z nadrzędnym job. |
| GOV-02 | PARTIAL | W każdej próbie stan 2 → 0. [Próba odmowy](../IT-0004/results.md). Otwarte ponowne użycie PID. |
| GOV-03 | FAIL | Dwie próby i trzy diagnostyki z przekroczeniem 384 MiB w PeakJobMemoryUsed. [Powtórka prowadzącego](review/memory-detail.json) potwierdza odmowę 1455 po 44 porcjach. Wzrost szczytu 8 404 992 B przy niezmienionej sumie PrivateUsage. Dwie pierwsze próby przerwano przed ponownym odczytem tożsamości i ustawień, zachowano wynik sprzątania. |
| SG04 | PARTIAL | W jednym porównaniu A i B uzyskały 8/8. 1688 wobec 29 903 tokenów pliku. Brak oceny czasu i kosztu wznowienia na żywo. |
| CG04 | PARTIAL | Po symulacji przerwania 10/10 zgodnych odbudów z ekstraktora w pamięci. Brakuje pomiaru eksportu z rzeczywistego indeksu. |

Sprawdzenie z katalogu AL — `rtk proxy python docs/evidence/IT-0005/review/verify.py`. Prowadzący współtworzył klienta, sprawdził dane niezależnym skryptem i powtórzył dwa przypadki po odrębnej publikacji. Kontrola nie obejmowała ponownego wykonania pełnej serii CPU.

**Decyzja.** R00 otwarte. [IT-0007](../IT-0007/plan.md) sprawdza skutki utraty właściciela oraz tożsamość procesu. W kolejnym pomiarze pamięci rozdzielić zapisany szczyt, rozmiar odrzuconego żądania i bieżące zobowiązanie procesów. Nie przesuwać pierwotnego progu.
