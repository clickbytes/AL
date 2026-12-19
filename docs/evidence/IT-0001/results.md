# IT-0001 — odtworzenie i przekazanie

2026-12-18 · 12:44–12:49 UTC · [Plan i protokół](plan.md) · [Roadmapa](../../ROADMAP.md)

**Decyzja** — przyjęto bazę do IT-0002 i IT-0003. AL/R00 pozostaje w toku. Zespół obejmował prowadzącego, autorów AL i SG oraz świeżą sesję eval. Prowadzący niezależnie odtworzył test runtime i sprawdził dane SG. Audyt CG przejrzał ten sam autor w osobnym przebiegu.

| Zadanie | Wynik | Dowód i ograniczenie |
|---|---|---|
| AL/01 | PASS | [Środowisko](al/environment.md) i zgodny commit. Obecne narzędzia x64. |
| AL/02 | PASS | [Pełny Verify](al/attempt-01/14-verify.log) kod 0 w 173 s. [Ponowiony runtime](eval/runtime-review.log) w osobnym czystym klonie potwierdził 6/6 PASS. To wyniki dla ModuleApps. |
| SG/01 | PASS | [Schemat](sg/schema.md), [wzorzec](sg/reference.json) i [przypadek ujemny](sg/invalid.json). Prowadzący ponownie wyciął zakresy z oryginalnych bajtów i przeliczył SHA-256. 18 rekordów zgodnych w obu kopiach, jeden brakujący cel GOV-99 tylko w próbie ujemnej. |
| CG/01 | PASS | [Audyt](cg/provenance.md). Porównano 2032 pliki z paczek npm. Powtórny przegląd dostarczonego JS potwierdza rejestrację query oraz osobną serializację wyniku i komunikatu o limicie (lib/dist/bin/codegraph.js 1073 i 1101–1104). |
| EVAL/01 | PASS w zakresie oceny treści | [Próba A](eval/score-a.md) daje 8/8. Izolacja proceduralna. DEV-01 i DEV-02 NOT RUN. |
| EVAL/02 | PASS | Powtórzona próba runtime, przegląd SG i CG, decyzje poniżej. |

**Przegląd odpowiedzialności.** Zmiana serializacji CodeGraph wpływa na adapter odczytu. O akceptacji decydują kryteria powiązane z rewizją, niezależnie od formatu odpowiedzi wyszukiwarki. Uprawnienie odczytu wystarcza do oceny. Test podstawialności adaptera zaplanowano w CG05.

**Przekazanie.** Inżynier AL może wykonać publikację statycznego EXE i osobno próbę PTY. Inżynier SG ma zweryfikować import z użyciem tego samego SHA-256. CG01 zbada zakres faktycznie dostępnych analizatorów. Zachować te same pytania dla wariantu B. Wynik A osiągnął maksimum punktacji, więc czas i koszt są szczególnie istotne w porównaniu. Brak zmian w repozytoriach źródłowych dostawców.
