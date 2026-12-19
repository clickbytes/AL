# IT-0008 — przegląd fazy A i przekazanie

2026-12-18 · [Plan](plan.md) · [Roadmapa](../../ROADMAP.md) · [Decyzje AL](../../adr/R00.md) · [Decyzja CodeGraph](../../adr/CG07.md)

**AL/R00 pozostaje otwarte.** Utrata klienta i odmowa alokacji nie przerwały kontrolowanej sesji. Wymuszone zakończenie właściciela zamknęło jej drzewo. Test GOV-03 przekroczył zarejestrowany próg szczytu pamięci. Osobna próba AOT na czystym Windows pozostaje niewykonana. Nie przechodzić do R01 na podstawie tych danych.

**SoftwareGraph działa lokalnie jako pilot.** Można odtworzyć dane zadania i zweryfikować przekazanie. SG06 i integracja z rzeczywistym indeksem pozostają otwarte. Prace są zapisane wyłącznie w AL. Nie zmieniano repozytorium ENTAGLE.

## Jak wrócić do pracy

[Karta następnych testów](next.md) zawiera hipotezy dotyczące pamięci i równoległego zapisu przekazania.

1. Zweryfikować zapis przez `rtk proxy python -B tools/r00/audit.py`. Kod 0 oznacza poprawną kontrolę archiwum zawierającego FAIL.
2. Użyć [procedury resume](handoff/results.md) z [current.json](handoff/current.json). Sprawdzić stan przed użyciem [notatki](handoff/current.md). Przy zmianie wejść porównać różnice i wykonać ponowną weryfikację.
3. Najbliższe zadanie AL/task/R00-session. Rozdzielić rezerwację przestrzeni adresowej i przyznawanie commit przy kontrolowanych alokacjach. [Ostatni wynik](retry/results.md) wskazuje, że po odrzuceniu 8 MiB bez zwalniania bloków pozostaje miejsce na 2 MiB. Nie powtarzać serii 320/384 MiB bez nowego pytania.
4. Najbliższe zadanie SG. Dodać do przekazania informację o poprzedniej wersji i test odrzucenia próby nadpisania nowszego stanu. Samo sprawdzenie skrótów nie wykrywa, że istnieje nowszy zestaw danych. Do uruchomienia indeksu potrzeba decyzji użytkownika.

## AL — stan dowodów

| Kryterium | Wynik w prototypie | Gdzie sprawdzić |
|---|---|---|
| Punkt odniesienia | PASS, osobny checkout i testy ModuleApps 0.3.0 | [IT-0001](../IT-0001/results.md) |
| AOT-01 | PARTIAL, obie publikacje przeszły próby, na systemie jest .NET | [Powtórzenia](al/results.md) oraz [skrypt dla osobnego obrazu](aot-offline/results.md) |
| PTY-01 | PASS na PowerShell i kontrolowanym TUI | [IT-0003](../IT-0003/results.md), [powtórka](al/attempt-02/pty.json) |
| SESS-01 | PASS, postęp i nowe wejście po utracie klienta oraz kontrolowanej odmowie | [Jedna sesja](combined/results.md), [awaria właściciela](../IT-0007/al/results.md) |
| GOV-01 | PASS w określonym oknie, 3 × 5% i 3 × 15% w każdej serii | [Pierwotna próba](../IT-0005/results.md) i [dwie serie powtórne](al/results.md). W próbie łączonej średnia mierzona przed awarią B, potem badany licznik. |
| GOV-02 | PARTIAL, start wstrzymany, odmowa i sprzątanie potwierdzone. Dwie różne instancje tego samego PID zaobserwowane, sprawdzenie starej referencji odtworzone po fakcie. | [Przypisanie](../IT-0004/results.md), [odtworzenie warunku](pid/results.md) |
| GOV-03 | FAIL przy 384 MiB. Rozmiar przyjętych alokacji zależy od limitu. Szczyt przekracza limit przy odmowie. | [Diagnostyka](../IT-0005/al/results.md), [pary 320/384](memory/results.md), [ponowienie 2/8](retry/results.md) |
| IPC-01, PTY-02, PERF-06/07 | PARTIAL. Odrębne kanały sterowania i danych działają na jednej sesji syntetycznej | [Granice próby](../IT-0006/results.md), [logi ostatniej serii](al/attempt-02/ipc/verify.log) |
| VT | Core do kolejnej próby, bez decyzji o rendererze | [Porównanie](vt/results.md) i [niejednoznaczność spacji](vt-padding/results.md) |

## SoftwareGraph i CodeGraph

- SG00–03. [Wzorzec](../IT-0001/sg/schema.md), [import](../IT-0002/sg/results.md), [planowanie i rewizje](../IT-0003/sg/results.md) zweryfikowane dla wybranego zakresu START.MD. Brak trwałego silnika ENTAGLE i pełnego indeksu projektu.
- SG04. [A/B](../IT-0005/eval/score-b.md) po 8/8 na odczycie specyfikacji. W innym zadaniu [wznowienie](handoff/results.md) dało 4/8, po dodaniu formatu raportu i nowego dowodu 8/8. Ostatni pakiet CLI miał 967 tokenów według pomocniczego kodowania. Nie mierzono kosztu całej rozmowy.
- SG05. [Sprawdzenie aktualności](../IT-0007/sg/results.md) na kryterium, raporcie i skompilowanym kodzie. [Regresja](sg/results.md) uruchamia nowy test kontrolowanego startu bez zależności od historycznej DLL. Pełne pokrycie wymagań pozostaje niezmierzone.
- SG06 i CG00–07. [Decyzja o CLI](../../adr/CG07.md) z odnośnikami do każdego pomiaru. Sprawdzono rzeczywisty brak indeksu i symulacje. Test dodatni na indeksie, pomiar całego grafu i wariant C to NOT RUN.
- Prowadzący niezależnie uruchomił `rtk proxy python -B tools/SoftwareGraph/verify_all.py` po zmianach. [37/37 testów](sg/review-final.log) oraz odczyt NO_INDEX bez zmiany pustego katalogu. Zależności i parametry w [raporcie](sg/results.md).

## Zakres przeglądu

Prowadzący integrował wyniki, odtwarzał publikacje i oceniał odpowiedzi sesji bez historii. Autor prób zasobów sprawdził ścieżki nowego testu łączonego i powtórzenia alokacji oraz surowe strumienie dziewięciu przebiegów. Nie był niezależny od pierwotnego kodu Job Object. Recenzja doprowadziła do sprawdzenia szczytu już przy pierwszej odmowie, przed ponowieniem. Kod utrzymuje odrębne odpowiedzialności za uchwyty, obserwacje, kontrolę klienta i interpretację raportów. Adapter CLI oddzielono od reguł wyboru testów oraz oceny dowodów. To prototypy, bez wdrożonego GUI, trwałego brokera i migracji stanu.

Wspólna sesja 2026-12-18 ma osobny budżet jednej godziny od 12:44:08 UTC. Stan dokumentuje prace w ośmiu identyfikatorach iteracji i powtórzenia prób. Godziny pracy agentów i łączny koszt tokenów nie były mierzone. Liczba raportów nie oznacza ośmiu zaliczonych bramek. W przypadku regresji zachować wejścia i wyniki, wyłączyć niedziałającą podpowiedź lub wariant prototypu oraz wrócić do ostatniej zweryfikowanej ścieżki zgodnie z ADR.

## Końcowa kontrola

- Polecenia z [README](../../../README.md) uruchomiono w katalogu AL. Bieżące przekazanie zwraca CURRENT dla 51 wejść. Zapis oceniony przed korektą weryfikatora zwraca STALE dla jednego pliku.
- Audyt archiwum potwierdził 76 skrótów, oddzielne listy wejść PID i sesji oraz zgodność 42 plików źródłowych z końcowym buildem. Pięć źródeł PTY różni się od wcześniejszej serii po dodaniu próby łączonej. Pozostawiono oba wyniki.
- 11/11 testów walidacji danych. Sprawdzono składnię zapisanych JSON i JSONL oraz istnienie celów lokalnych odnośników Markdown. SHA-256 START.MD pozostał `6601389b9a0fac6db0d5fa9d48fdf13060e914d166232265425c3bf7876194a7`.
- Brak repozytorium Git oraz indeksu CodeGraph w AL. Publikacje dotnet wykonywano lokalnie. Nie wykonano commitu ani zapisu do GitHub. Dalsza praca według [karty testów](next.md).
