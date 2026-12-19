**Pierwszy krok (§13, R00 pkt 1, §2.2)**  
W osobnym checkout odtworzyć build i testy ModuleApps 0.3.0 z `main` na commicie `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`. Zapisać wersje narzędzi i systemu hosta.

**Dowody zakończenia R00 (§13, pkt 2–6 i Exit gate, §14.2)**

- **AOT-01** — Release Native AOT win-x64 działa bez zainstalowanego runtime .NET i obsługuje operację typowaną. Sprawdzić kontrakty, ostrzeżenia IL i zależności natywne. Porównać z wersją managed.
- **PTY-01, SESS-01, GOV-01–03** — przetestować PowerShell i TUI. W tej samej sesji ConPTY z limitami CPU i commit dla drzewa po odłączeniu i awarii klienta licznik potomka nadal rośnie. Nowy klient potwierdza właściciela, generację, proces i działające wejście. Jawne zamknięcie kończy drzewo. CPU ocenić w ustalonym wcześniej oknie i tolerancji. Osobno sprawdzić limit pamięci syntetycznymi alokacjami.
- **IPC-01** — porównać pojedynczy proces z named pipe, sprawdzić anulowanie, przeciążenie kolejki i dostępność krytycznych komend.
- Zapisać decyzje w ADR oraz surowe CSV/JSON z konfiguracją, środowiskiem, powtórzeniami, statystykami i ograniczeniami (§14.3).

**Błąd przypisania (§8.3, R00 pkt 4, GOV-02)**  
W osobnej próbie utworzyć proces zawieszony, wymusić odmowę przypisania do Job Object. Przy wymaganym twardym limicie oczekiwać jawnego błędu, braku wznowienia i wykonania znacznika startowego. Potwierdzić usunięcie procesu, uwzględniając ponowne użycie PID.

**Stan (§16.4)**  
Udokumentowano wersję odniesienia i decyzje koncepcyjne. Pomiarów ModuleApps nie powtórzono, AL nie skompilowano, zgodność zależności z AOT pozostaje do sprawdzenia. Wyciąg nie zawiera raportów wykonania. Brak podstaw do uznania R00 za zaliczone.
