# IT-0004 — kontrolowany start i dowód odmowy

2026-12-18 · [Plan](plan.md) · [Roadmapa](../../ROADMAP.md)

**AL PASS dla dwóch prób startu. GOV-02 PARTIAL** ze względu na brak faktycznego ponownego użycia PID. [Raport](al/containment.md). Prowadzący opublikował kod niezależnie i potwierdził [odmowę Windows nr 5 oraz działanie kontroli dodatniej](review-containment.json). Brak uprawnień do przypisania pozostawił proces bez wznowienia, bez znacznika i z kodem wyjścia 80. Prawidłowa próba wykazała dwa procesy w job i zero po zamknięciu. Podczas przeglądu sprawdzono trzymanie uchwytów przez czas pomiaru, odczyt czasu utworzenia i porównanie wspólnej komendy w obu wariantach.

**SG05 część 1 PASS.** [Wyniki adaptera](sg/results.md). Powtórzenie walidacji na własnym raporcie dało kod 0. Na osobnych kopiach usunięto czas utworzenia, podmieniono czas potomka, zrównano PID, zanegowano członkostwo, ustawiono jeden aktywny proces po sprzątaniu lub uszkodzono skrót komendy. Wszystkie sześć wersji odrzucono. Test poprawnej odmowy stanowi dowód dla wskazanej próby. Status całego wymagania nadal zależy od pozostałych kryteriów.

**CG03 PARTIAL.** [CLI, MCP i SDK](cg/results.md). Potwierdzono trzy zachowania przy braku indeksu. MCP sprawdzono statycznie. W fazie adaptera testować niepełne dane również przy kodzie 0.

**Przekazanie.** Przejść do [pomiaru limitów](../IT-0005/plan.md). Rozróżniać czas CPU całego drzewa, przydział cykli i pamięć commit. Próba wymuszenia ponownego użycia PID musi pozostać ograniczona zasobowo.
