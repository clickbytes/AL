**Pierwszy krok (§15.1 pkt 1–2, §13).** Sprawdzić AGENTS/README, stan repozytorium i bramek R00–R11. Dla pierwszej otwartej bramki prerejestrować plan i test. §13 odsyła do karty IT-0001 w `docs/ROADMAP.md#start`. Jej treści nie można potwierdzić z samego START.MD. Pierwsze zadanie R00 (§13 pkt 1, §2.2) to przypięcie ModuleApps 0.3.0 do `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`, odtworzenie kompilacji i testów w osobnym checkout oraz zapis OS i narzędzi.

**Zamknięcie R00 (§13, §14.2–3).**

- **AOT-01** — opublikowany Release win-x64 bez doinstalowanego .NET wykonuje typowaną operację. Udokumentować zależności natywne i wyjaśnić ostrzeżenia IL.
- **PTY-01, SESS-01, GOV-01–03** — w tej samej sesji ConPTY z PowerShell i potomkiem potwierdzić limity CPU i commit drzewa. Przy nasyceniu mierzyć CPU w ustalonym wcześniej oknie z określoną tolerancją. Osobno sprawdzić stopniowe alokacje i reakcję na limit. Po odłączeniu i awarii klienta licznik rośnie, nowy klient potwierdza właściciela, generację, proces i działające wejście. Jawne zamknięcie sprząta drzewo. Sprawdzić ponowne użycie PID.
- Zachować surowe logi, CSV/JSON, konfigurację, porównania managed/AOT, VT i transportów, ADR, raport, ograniczenia i instrukcję odtworzenia.

**Błąd przypisania (§8.3, R00 pkt 4, GOV-02).** Osobno utworzyć zawieszony proces wymagający twardego limitu. Wymusić odmowę przypisania do Job przed wznowieniem. Potwierdzić jawny błąd, brak znacznika pierwszej instrukcji i brak pozostawionych procesów.

**Stan (§2.2, §14.1, §16.4).** Opisano istniejące mechanizmy ModuleApps. Pomiarów nie powtórzono. Autorzy specyfikacji nie skompilowali AL ani nie zweryfikowali wszystkich zależności AOT. Cele wydajnościowe pozostają hipotezami. Testów projektu nie uruchamiałem.
