# IT-0006 — sterowanie i sugestie testów

2026-12-18 · [Plan](plan.md) · [AL](al/results.md) · [CG05 i SG06](sg/results.md)

**AL PASS w prototypie IPC.** Prowadzący przeliczył sześć logów za pomocą `rtk proxy python spikes/AL.IpcProbe/verify.py docs/evidence/IT-0006/al/attempt-01 docs/evidence/IT-0003/al/pty-01.json`. Łącznie 192 MiB, zgodne SHA-256 i kwantyle. W trakcie zatrzymania odbiorcy p95 dla pipe wyniosło 105,5–109,6 µs. Pierwsze i ostatnie potwierdzenia pod obciążeniem przypadają na wczesną fazę transferu. Nie da się z nich wyznaczyć opóźnienia przez cały czas trwania pracy. W prototypie zmiana szerokości jest potwierdzeniem polecenia w pamięci. Przed zamknięciem IPC-01 i PERF-07 trzeba użyć żywego PTY i niekooperującego odbiorcy. Dla PERF-06 i PTY-02 otwarte pozostają wielosesyjność, limit pamięci całości i długotrwały napływ danych.

**SG06 i CG05 PARTIAL.** Recenzja kodu i testy w osobnej kompilacji potwierdziły obsługę braku indeksu oraz zachowanie statusu zadania. Porównano pola JSON z [CLI 1.6.7](https://github.com/colbymchenry/codegraph/blob/1dd70eb2f9987e2110f8962557f467f6107a94ae/src/bin/codegraph.ts#L1365-L1426), w tym komunikaty o obcięciu wyników na stderr. Po recenzji dodano kontrolę oczekujących powiązań i obcej ścieżki w wyniku impact. [Dodatnie dopasowanie](sg/simulated-match.json) jest symulacją. Zgodność z rzeczywistym indeksem pozostaje do sprawdzenia.

**Dalej.** [IT-0007](../IT-0007/plan.md) rozdziela awarię właściciela od utraty klienta oraz sprawdza aktualność dowodów i wiązania C#.
